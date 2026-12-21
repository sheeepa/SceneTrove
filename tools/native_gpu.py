"""GPU build worker. The parent permits document and preview batches only."""
import json
import os
import sys
import time
from io import BytesIO
from pathlib import Path

API='semantic-v1/encode-1'


def require(value):
    if not value:
        raise ValueError('unavailable build component or invalid frame')


def serve(stream,out):
    # Root and precision are fixed once by the host; clients cannot set environment variables.
    sys.path.insert(0,str(Path(os.environ['SHIJING_ACCELERATOR'])/'cuda'))
    dtype=os.environ['SHIJING_BUILD_DTYPE']
    require(dtype in ('fp32','bf16'))
    import torch
    import transformers as hf
    from PIL import Image
    torch.set_num_threads(5)
    torch.set_num_interop_threads(1)
    require(torch.__version__=='2.9.1+cu128' and hf.__version__=='5.21.1')
    require(torch.cuda.is_available() and torch.cuda.device_count()==1 and
            torch.cuda.mem_get_info()[0]>6000*1024**2)
    torch.set_float32_matmul_precision('highest')
    if dtype=='bf16':
        require(torch.cuda.is_bf16_supported())
    hf.logging.disable_progress_bar()
    hf.logging.set_verbosity_error()
    path=Path.cwd()/'gem'
    local=dict(local_files_only=True,trust_remote_code=False)
    config=hf.AutoConfig.from_pretrained(path,**local)
    config.audio_config=None
    processor=hf.AutoProcessor.from_pretrained(path,**local,padding_side='right')
    model,info=hf.EmbeddingGemma2Model.from_pretrained(path,**local,config=config,
        dtype=torch.bfloat16 if dtype=='bf16' else torch.float32,
        use_safetensors=True,weights_only=True,output_loading_info=True)
    require(not any(info.get(k) for k in ('unexpected_keys','missing_keys','mismatched_keys','error_msgs')))
    model.eval().to('cuda')
    require(model.audio_tower is None and all(p.device.type=='cuda' for p in model.parameters()))
    while line:=stream.readline(262145):
        started=time.perf_counter()
        require(len(line)<=262144 and line.endswith(b'\n'))
        msg=json.loads(line)
        require(set(msg)=={'api','seq','key','vision','role','texts','sizes'} and msg['api']==API and msg['key']=='gem')
        role=msg['role']
        require(role in ('documents','pictures') and msg['vision']==(role=='pictures'))
        texts,sizes=msg['texts'],msg['sizes']
        require(bool(texts)==(role=='documents') and bool(sizes)==(role=='pictures') and
                max(len(texts),len(sizes))<=8 and sum(sizes)<=33554432)
        require(torch.cuda.mem_get_info()[0]>1536*1024**2)
        images=[]
        for n in sizes:
            require(type(n) is int and 0<n<=16777216)
            with Image.open(BytesIO(stream.read(n)),formats=['PNG']) as im:
                require(im.width<=4096 and im.height<=4096 and im.width*im.height<=4194304)
                images.append([im.convert('RGB')])
        prompts=['task: search result | query: '+s for s in texts] if texts else None
        with torch.inference_mode():
            batch=processor(text=prompts,images=images or None,padding=True,return_tensors='pt').to('cuda')
            require(batch.input_ids.shape[-1]<=2048)
            hidden=model(**batch).last_hidden_state.float()
            mask=batch.attention_mask.unsqueeze(-1)
            values=torch.nn.functional.normalize((hidden*mask).sum(1)/mask.sum(1).clamp_min(1)).cpu()
            require(values.shape==(len(images or texts),768) and torch.isfinite(values).all().item())
            response=dict(api=API,seq=msg['seq'],key='gem',role=role,vision=msg['vision'],
                          device='cuda-'+dtype,values=values.tolist(),ms=(time.perf_counter()-started)*1000)
            out.write((json.dumps(response,allow_nan=False,separators=(',',':'))+'\n').encode('ascii'))
            out.flush()
            del batch,hidden,mask,values


if __name__=='__main__':
    serve(sys.stdin.buffer,sys.stdout.buffer)
