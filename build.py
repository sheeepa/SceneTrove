"""Build the complete unbranded Windows edition using locked inputs. Python 3.11+ stdlib."""
from argparse import ArgumentParser
from hashlib import sha256
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import json
import os
import shutil
import struct
import subprocess
import sys
import zlib

ROOT = Path(__file__).resolve().parent
EDITION = '1.1.0-beta.1-community'
FX = '10.0.16'


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(path):
    return sha256(path.read_bytes()).hexdigest()


def copy(source, dest):
    if dest.exists():
        require(sha(source) == sha(dest), 'Conflicting output ' + dest.name)
        return
    dest.parent.mkdir(parents=True, exist_ok=True)
    with source.open('rb') as r, dest.open('xb') as w:
        shutil.copyfileobj(r, w)


def icon(path):
    """A generic grid, independent of official artwork."""
    def chunk(tag, data):
        return struct.pack('>I', len(data)) + tag + data + struct.pack('>I', zlib.crc32(tag + data))
    sizes = (16, 32, 48, 64, 128, 256)
    index = struct.pack('<HHH', 0, 1, len(sizes))
    body = b''
    for n in sizes:
        rows = bytearray()
        for y in range(n):
            rows.append(0)
            for x in range(n):
                u, v = (x+.5)*36/n, (y+.5)*36/n
                lit = 6 <= u < 30 and (7 <= v < 16 or 20 <= v < 29 and (u < 17 or u >= 20))
                rows.extend((153,206,218,255) if lit else (35,35,37,255))
        png = (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB',n,n,8,6,0,0,0))
               + chunk(b'IDAT',zlib.compress(rows,9)) + chunk(b'IEND',b''))
        index += struct.pack('<BBBBHHII', n%256,n%256,0,0,1,32,len(png),6+16*len(sizes)+len(body))
        body += png
    with path.open('xb') as f:
        f.write(index + body)


def main():
    parser = ArgumentParser(description=__doc__)
    parser.add_argument('--out', required=True, type=Path, help='A fresh local output directory')
    parser.add_argument('--feed', type=Path, help='Offline NuGet directory')
    parser.add_argument('--wix', type=Path, help='Optional folder with both pinned WiX nupkgs')
    parser.add_argument('--offline', action='store_true')
    parser.add_argument('--test', action='store_true', help='Run reader tests and desktop self-check')
    opts = parser.parse_args()
    require(os.name == 'nt' and (not opts.offline or opts.feed), 'Windows x64, use --feed with --offline')
    output = opts.out.absolute()
    require(not os.path.lexists(output) and output.resolve() == output and
            not any(c in str(output) for c in ';,%"'), 'Choose a fresh local directory with a simple name')
    output.mkdir(parents=True)
    temp = output/'Temp'
    temp.mkdir()
    image = output/'Portable'
    app = image/'App'
    plan = json.loads((ROOT/'packaging/files.json').read_bytes())
    env = dict(os.environ, TMP=str(temp), TEMP=str(temp),
               DOTNET_CLI_TELEMETRY_OPTOUT='1', AVALONIA_TELEMETRY_OPTOUT='1',
               DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true', MSBUILDDISABLENODEREUSE='1',
               WIX_CLI_TELEMETRY_OPTOUT='1', DOTNET_PROCESSOR_COUNT='2',
               UseSharedCompilation='false')
    def run(*args, cwd=ROOT):
        subprocess.run(args, cwd=cwd, env=env, check=True)
    def capture(*args):
        return subprocess.check_output(args, cwd=ROOT, env=env, encoding='utf8').strip()
    require(capture('dotnet','--version') == '10.0.405','Check .NET SDK version')
    dotnet = Path(shutil.which('dotnet')).resolve().parent
    sdk = dotnet/'shared/Microsoft.NETCore.App'/FX
    require(sdk.is_dir(),'Use the matching x64 .NET runtime')
    feed = opts.feed.resolve(strict=True) if opts.feed else 'https://api.nuget.org/v3/index.json'
    mark = output/'Trial.ico'
    icon(mark)
    scene = None
    for role in ('SceneWorker','Avalonia','Mcp','PresetWorker'):
        stage = output/role
        project = ROOT/'desktop'/role
        common = ['--artifacts-path', output/('scene' if role=='SceneWorker' else 'build'),
                  '-m:1','-p:Version=1.1.0-beta.1','-p:SceneTroveManagedDesktop=true']
        run('dotnet','restore',project,*common,'--source',feed,'--locked-mode',*(['-p:NuGetAudit=false'] if opts.offline else []))
        for f in common[1].rglob('*.nuget.g.targets'):
            require('Avalonia.BuildServices.targets' not in f.read_text('utf-8-sig'),'Unexpected build service')
        flags = ['-p:AppHostRelativeDotNet=runtime','-p:AppHostDotNetSearch=AppRelative',
                 '-p:IncludeSourceRevisionInInformationalVersion=false','-p:InformationalVersion='+EDITION,
                 '-p:FileVersion=1.1.0.1','-p:Company=Community','-p:Product=Community asset library',
                 '-p:DebugType=None','-p:DebugSymbols=false']
        if role == 'Avalonia':
            flags += ['-p:SceneWorkerDigest='+scene,'-p:TrialIcon='+str(mark)]
        run('dotnet','publish',project,*common,'-c','Release','--no-restore','--no-self-contained',
            *flags,'-o',stage)
        names = plan[role]
        require(sorted(f.name for f in stage.iterdir() if f.is_file()) == sorted(names),
                'Unexpected publish output for '+role)
        for name in names:
            copy(stage/name,app/name)
        if role=='SceneWorker':
            scene=sha256(b''.join(bytes.fromhex(sha(app/k)) for k in names)).hexdigest()
        if role=='Avalonia':
            for name in plan['native']:
                copy(stage/name,app/name)
            assembly=(app/'SceneTrove.Avalonia.dll').read_bytes()
            require(scene.encode() in assembly,'Reader binding failed')
    for name,digest in plan['runtime'].items():
        require(sha(dotnet/name)==digest, 'Runtime does not match the reviewed x64 SDK '+name)
        copy(dotnet/name,app/'runtime'/name)
    for key in plan['guides']:
        if key!='VERSION':
            copy(ROOT/'guide'/key,image/key)
    (image/'VERSION').write_bytes((EDITION+'\n').encode())
    files = {p.relative_to(image).as_posix():sha(p) for p in image.rglob('*') if p.is_file()}
    require(len(files)==322,'Unexpected application layout')
    ledger = image/'Payload.sha256'
    ledger.write_bytes(''.join(f'{files[k]}  {k}\n' for k in sorted(files)).encode())
    files[ledger.name] = sha(ledger)
    if opts.wix:
        from packaging_windows import create_setup
        create_setup(opts.wix.resolve(strict=True),output,image,files,env)
    marker = image/'Portable.json'
    marker.write_bytes(b'{"format":1,"mode":"portable"}')
    files[marker.name] = sha(marker)
    archive = output/'CommunityPortable.zip'
    with ZipFile(archive,'x',compression=ZIP_DEFLATED) as z:
        for key in sorted(files):
            z.write(image/key,key)
    with ZipFile(archive) as z:
        require(sorted(z.namelist())==sorted(files) and all(sha256(z.read(k)).hexdigest()==v
                for k,v in files.items()),'Portable verification failed')
    if opts.test:
        run(sys.executable,'-I','-B',ROOT/'checks/media_checks.py',app/'SceneTrove.SceneWorker.exe',cwd=temp)
        test = ROOT/'checks/Checks.csproj'
        flags = ['--artifacts-path',output/'checks','-p:ProgramDirectory='+str(app)]
        run('dotnet','restore',test,*flags,'--source',feed,'--locked-mode',
            *(['-p:NuGetAudit=false'] if opts.offline else []))
        run('dotnet','build',test,*flags,'--no-restore','-c','Release','-m:1')
        run('dotnet',output/'checks/bin/Checks/release/Checks.dll',cwd=temp)
        run(app/'SceneTrove.Avalonia.exe','--self-check',cwd=temp)
        require(all(sha(image/k)==v for k,v in files.items()),'Application files changed during test')
    print('OK',archive,sha(archive))


if __name__=='__main__':
    main()
