"""Offline image annotation. Reuses the seven-field vision_pilot prompt and decode contract."""
import base64
import contextlib
import hashlib
import http.client
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import sys
import time

PROMPT="""你是游戏场景美术，请给缩略图中表现的物体做精简中文标注。只描述清楚可见的特征，忽略背景、地面格子和阴影，不猜用途。不是现实中的玩具或塑料摆件。看不清就填“不确定”。
object 具体物件的常用中文名；
part 单独一个物件是整件，单独零件是部件，多个物件才是组合；
colors 主体上最显著的1到2种颜色；
materials 表现出的主要材料，天然植物和花草用“植物”，石块用“岩石”，看不到纹理的白模灰模用“不确定”，不要猜塑料；
wear 描述明显的锈斑、磨损、植被覆盖等表面特征，无明显特征填“不确定”；
structure 最有辨识度的可见形状、部件和数量，8到20字；
style 选写实、卡通、手绘、低多边形或不确定。"""
FIELDS=('object','part','colors','materials','wear','structure','style')
SCHEMA=dict(type='object',properties={k:dict(type='string') for k in FIELDS},
            required=list(FIELDS),additionalProperties=False)
SCHEMA['properties']['part']['enum']=['整件','部件','组合','不确定']
SEED,TEMPERATURE,MAX_TOKENS,MIN_IMAGE_TOKENS,MAX_IMAGE_TOKENS=101,0,150,64,256
PROTOCOL='caption-1'
GPU=bool(os.environ.get('SHIJING_ACCELERATOR'))
MODEL='Qwen3VL-2B-Instruct-Q4_K_M.gguf'
PROJECTION='mmproj-Qwen3VL-2B-Instruct-F16.gguf'


def require(value):
    if not value:
        raise ValueError('caption input or output')


class Caption:
    def __init__(self):
        self.server=None
        self.token=secrets.token_hex(32)

    def call(self,route,body=None,timeout=90):
        require(self.server.poll() is None)
        with contextlib.closing(http.client.HTTPConnection('127.0.0.1',self.port,timeout=timeout)) as conn:
            conn.request('POST' if body else 'GET',route,json.dumps(body,ensure_ascii=False).encode('utf8') if body else None,
                         {'Authorization':'Bearer '+self.token,'Content-Type':'application/json'})
            response=conn.getresponse()
            data=response.read(262145)
            if response.status==503:
                raise ConnectionRefusedError()
            require(response.status==200 and len(data)<=262144)
            return json.loads(data)

    def start(self):
        weights=Path.cwd()/'caption'
        root=Path(os.environ['SHIJING_ACCELERATOR'])/'vulkan' if GPU else weights
        require((root/'ggml-vulkan.dll').is_file()==GPU and not (root/'ggml-rpc.dll').exists())
        with socket.socket() as local:
            local.bind(('127.0.0.1',0))
            self.port=local.getsockname()[1]
        device=['--device','Vulkan0','--mmproj-device','Vulkan0','-ngl','all'] if GPU else [
            '--device','none','--mmproj-device','none','--no-mmproj-offload','-ngl','0']
        args=[root/'llama-server.exe','-m',weights/MODEL,'--mmproj',weights/PROJECTION,
              '--host','127.0.0.1','--port',str(self.port),'--offline','--no-webui',
              *device,
              '-np','1','-c','2048','-t','5','-tb','5','--cache-ram','0',
              '--image-min-tokens',str(MIN_IMAGE_TOKENS),'--image-max-tokens',str(MAX_IMAGE_TOKENS)]
        self.server=subprocess.Popen(args,env=dict(os.environ,LLAMA_API_KEY=self.token),cwd=root,
                     creationflags=subprocess.CREATE_NO_WINDOW|subprocess.BELOW_NORMAL_PRIORITY_CLASS,
                     stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
        for _ in range(160):
            try:
                if self.call('/health',timeout=1).get('status')=='ok':
                    return
            except OSError:
                pass
            time.sleep(.25)
        raise TimeoutError()

    def describe(self,image):
        url='data:image/png;base64,'+base64.b64encode(image).decode('ascii')
        msg=[dict(role='user',content=[dict(type='image_url',image_url=dict(url=url)),dict(type='text',text=PROMPT)])]
        response=self.call('/v1/chat/completions',dict(model='local',messages=msg,temperature=TEMPERATURE,
            seed=SEED,max_tokens=MAX_TOKENS,response_format=dict(type='json_schema',
            json_schema=dict(name='asset',strict=True,schema=SCHEMA))))
        fields=json.loads(response['choices'][0]['message']['content'])
        require(set(fields)==set(FIELDS) and all(isinstance(v,str) and 0<len(v.strip())<=120 and
                not any(ord(c)<32 for c in v) for v in fields.values()))
        require(fields['part'] in SCHEMA['properties']['part']['enum'])
        return fields

    def stop(self):
        if self.server is not None and self.server.poll() is None:
            self.server.terminate()
            try:
                self.server.wait(timeout=6)
            except subprocess.TimeoutExpired:
                self.server.kill()
                self.server.wait()


def serve(stream,out):
    engine=Caption()
    try:
        while line:=stream.readline(4097):
            require(len(line)<=4096 and line.endswith(b'\n'))
            msg=json.loads(line)
            require(type(msg) is dict and set(msg)=={'api','size','image'} and msg['api']==PROTOCOL and
                    type(msg['size']) is int and 0<msg['size']<=16777216)
            image=stream.read(msg['size'])
            require(len(image)==msg['size'] and hashlib.sha256(image).hexdigest()==msg['image'] and
                    image.startswith(b'\x89PNG\r\n\x1a\n') and image.endswith(b'IEND\xaeB\x60\x82'))
            if engine.server is None:
                engine.start()
            result=engine.describe(image)
            out.write((json.dumps(dict(api=PROTOCOL,image=msg['image'],device='vulkan' if GPU else 'cpu',fields=result),
                        ensure_ascii=False,separators=(',',':'))+'\n').encode('utf8'))
            out.flush()
    finally:
        engine.stop()


if __name__=='__main__':
    serve(sys.stdin.buffer,sys.stdout.buffer)
