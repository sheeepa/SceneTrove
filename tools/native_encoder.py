"""Private offline model process. Byte frames only, no catalog, file arguments or network APIs."""
from io import BytesIO
import json
from pathlib import Path
import os
import sys
import time

PROTOCOL = 'semantic-v1/encode-2'
PREVIOUS = 'semantic-v1/encode-1'
LOCAL = dict(local_files_only=True, trust_remote_code=False)


def require(value):
    if not value:
        raise ValueError('invalid frame or component')


def package():
    import torch
    # Foreground requests sharing one approved editor are capped at one CPU thread.
    torch.set_num_threads(1 if os.environ.get('OMP_NUM_THREADS')=='1' else 2)
    torch.set_num_interop_threads(1)
    require(torch.version.cuda is None and not torch.cuda.is_available() and not torch.cuda.is_initialized())
    import transformers as hf
    require(torch.__version__=='2.9.1+cpu' and hf.__version__=='5.21.1')
    hf.logging.set_verbosity_error()
    hf.logging.disable_progress_bar()
    return torch, hf


class Encoder:
    def __init__(self, key, vision):
        torch, hf = package()
        self.torch = torch
        self.key = key
        self.vision = vision
        require(key in ('gem','bge','siglip','dino') and type(vision) is bool)
        root = Path.cwd()
        path = root if key == 'gem' and (root/'config.json').is_file() else root/key
        opts = dict(**LOCAL, dtype=torch.float32, use_safetensors=key!='bge',
                    weights_only=True, output_loading_info=True)
        if key=='gem':
            config=hf.AutoConfig.from_pretrained(path,**LOCAL)
            config.audio_config=None
            if not vision:
                config.vision_config=None
            self.proc=hf.AutoProcessor.from_pretrained(path,**LOCAL,padding_side='right')
            model,info=hf.EmbeddingGemma2Model.from_pretrained(path,config=config,**opts)
            require(model.audio_tower is None and (model.vision_tower is not None)==vision)
        elif key=='bge':
            require(not vision)
            self.proc=hf.AutoTokenizer.from_pretrained(path,**LOCAL,use_fast=True)
            model,info=hf.AutoModel.from_pretrained(path,**opts)
        elif key=='dino':
            require(vision)
            self.proc=hf.BitImageProcessor.from_pretrained(path,local_files_only=True)
            model,info=hf.Dinov2Model.from_pretrained(path,**opts)
        else:
            self.proc=hf.AutoTokenizer.from_pretrained(path,**LOCAL,use_fast=True)
            if vision:
                self.picture=hf.SiglipImageProcessor.from_pretrained(path,local_files_only=True)
            model,info=hf.SiglipModel.from_pretrained(path,**opts)
        extra=[k for k in info.get('unexpected_keys',()) if not k.startswith(('lm_head.','cls.')) and not k.endswith('position_ids')]
        missing=[k for k in info.get('missing_keys',()) if 'pooler.' not in k]
        require(not (extra or missing or info.get('mismatched_keys') or info.get('error_msgs')))
        self.model=model.eval()
        require(all(x.device.type=='cpu' for x in self.model.parameters()))

    def encode(self, role, texts, pictures, *, titles=None, legacy=False):
        torch=self.torch
        require(role in ('query','documents','pictures','combined'))
        require(bool(texts)==(role!='pictures') and bool(pictures)==(role in ('combined','pictures')))
        require(not pictures or self.vision)
        require(not texts or not pictures or len(pictures)==len(texts))
        require(all(isinstance(t,str) and 0<len(t)<=2048 for t in texts))
        require(titles is None or (not legacy and self.key=='gem' and role=='documents'
                and type(titles) is list and len(titles)==len(texts)
                and all(t is None or (isinstance(t,str) and 0<len(t)<=256) for t in titles)))
        images=[]
        if pictures:
            from PIL import Image, ImageOps
            for data in pictures:
                with Image.open(BytesIO(data),formats=['PNG']) as image:
                    require(0<image.width<=4096 and 0<image.height<=4096 and image.width*image.height<=4194304)
                    require(getattr(image,'n_frames',1)==1)
                    pixels=ImageOps.exif_transpose(image) if self.key=='gem' and not legacy else image
                    images.append(pixels.convert('RGB'))
        with torch.inference_mode():
            if self.key=='gem':
                # Match the processor's template: media-only inputs have no task text.
                # Only our own image placeholder may be expanded by the processor.
                def literal(value):
                    return value if legacy else value.replace('<|','＜|')
                if role=='documents' and not legacy:
                    names=titles if titles is not None else [None]*len(texts)
                    prompts=['title: '+(literal(title).strip() if title and title.strip() else 'none')
                             +' | text: '+literal(body) for title,body in zip(names,texts,strict=True)]
                elif texts:
                    prefix='task: search result | query: '+(self.proc.image_token if images else '')
                    prompts=[prefix+literal(t) for t in texts]
                else:
                    prompts=None
                tok=self.proc(text=prompts,images=[[im] for im in images] if images else None,
                              padding=True,return_tensors='pt')
                # Keep the local CPU ceiling. Do not silently truncate a media span or a query.
                require(tok.input_ids.shape[-1]<=2048)
                h=self.model(**tok).last_hidden_state.float()
                m=tok.attention_mask.unsqueeze(-1)
                z=(h*m).sum(1)/m.sum(1).clamp_min(1)
            elif self.key=='bge':
                if role=='query':
                    texts=['为这个句子生成表示以用于检索相关文章：'+s for s in texts]
                tok=self.proc(texts,padding=True,truncation=True,max_length=128,return_tensors='pt')
                z=self.model(**tok).last_hidden_state[:,0]
            elif self.key=='dino':
                require(role=='pictures')
                z=self.model(pixel_values=self.proc(images=images,return_tensors='pt').pixel_values).pooler_output
            elif images:
                require(role=='pictures')
                z=self.model.get_image_features(pixel_values=self.picture(images=images,return_tensors='pt').pixel_values)
            else:
                tokens=self.proc([s.lower() for s in texts],padding='max_length',max_length=64,
                                 truncation=True,return_tensors='pt')
                z=self.model.get_text_features(input_ids=tokens.input_ids)
            if not isinstance(z,torch.Tensor):
                z=z.pooler_output
            z=torch.nn.functional.normalize(z.float()).cpu()
            require(z.shape==(len(texts or images),768) and torch.isfinite(z).all().item())
            return z.tolist()


def serve(stream, out):
    model=None
    while line:=stream.readline(262145):
        start=time.perf_counter()
        require(len(line)<=262144 and line.endswith(b'\n'))
        msg=json.loads(line)
        require(type(msg) is dict and msg.get('api') in (PROTOCOL,PREVIOUS))
        legacy=msg['api']==PREVIOUS
        fields={'api','seq','key','vision','role','texts','sizes'}
        require(set(msg)==(fields if legacy else fields|{'titles'}))
        seq=msg['seq']
        key=msg['key']
        require(type(seq) is str and seq.isdecimal() and len(seq)<=20)
        sizes=msg['sizes']
        require(type(sizes) is list and len(sizes)<=8 and all(type(n) is int and 0<n<=16777216 for n in sizes))
        require(sum(sizes)<=33554432 and type(msg['texts']) is list and len(msg['texts'])<=8)
        pictures=[stream.read(n) for n in sizes]
        require([len(v) for v in pictures]==sizes)
        if model is None:
            model=Encoder(key,msg['vision'])
        require(key==model.key and msg['vision']==model.vision)
        result=model.encode(msg['role'],msg['texts'],pictures,titles=msg.get('titles'),legacy=legacy)
        response=dict(api=msg['api'],seq=str(seq),key=key,vision=model.vision,role=msg['role'],
                      values=result,device='cpu',ms=round((time.perf_counter()-start)*1000,3))
        out.write((json.dumps(response,allow_nan=False,separators=(',',':'))+'\n').encode('ascii'))
        out.flush()


if __name__=='__main__':
    serve(sys.stdin.buffer,sys.stdout.buffer)
