"""Verify local unsigned Windows release files. Reads files only. No installation or network."""
from hashlib import sha256
from pathlib import Path
import json
import re
import sys
from zipfile import ZipFile

BLENDER_DIR = 'integrations/Blender/scenetrove_bridge/'
BLENDER_FILES = {'__init__.py','NOTICE','COPYING','LICENSE-Apache-2.0','README.md'}
UE_ZIP = 'SceneTroveBridge-UE5.9-Source.zip'
UE_DIR = 'integrations/UnrealEngine/SceneTroveBridge/'
UE_CODE = {
    'SceneTroveBridge.uplugin',
    'Source/SceneTroveBridge/SceneTroveBridge.Build.cs',
    *('Source/SceneTroveBridge/Private/'+n for n in
      ('NativePackages.h','NativeReturn.h','ProjectHistory.h','SessionLink.h','SceneTroveBridge.cpp'))
}
UE_FILES = UE_CODE | {'LICENSE','NOTICE','README.md','BUILD.md'}

NAMES = {UE_ZIP,'SceneTroveSetup.exe','SceneTrovePortable.zip','SceneTrove-Guide.zip','Third-Party-Notices.zip',
         'SceneTrove-1.1.0-beta.1.cdx.json','Payload.json','Components.csv','SceneTrove-1.1.0-beta.1-Source.zip',
         'SceneTroveBlender.zip','ReleaseManifest.json'}


def check(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    with path.open('rb') as stream:
        import hashlib
        return hashlib.file_digest(stream,'sha256').hexdigest()


def contents(path):
    members={}
    with ZipFile(path) as z:
        total=0
        for item in z.infolist():
            k=item.filename
            total+=item.file_size
            check(item.orig_filename==k and not item.is_dir() and total < 384<<20 and item.file_size < 256<<20 and
                  (item.external_attr >> 16) & 0o170000 != 0o120000 and
                  not re.search(r'[\\:\x00-\x1f]',k) and
                  all(c not in ('','.','..') and not c.endswith((' ','.')) for c in k.split('/'))
                  and k not in members,'Unsafe or duplicate member')
            members[k]=sha256(z.read(item)).hexdigest()
    check(len(set(n.casefold() for n in members))==len(members),'Ambiguous archive paths')
    return members


def check_bridge(source,plugin,info):
    wanted={UE_DIR+k for k in UE_FILES}
    wanted.update(BLENDER_DIR+k for k in BLENDER_FILES)
    actual={k for k in source if k.casefold().startswith('integrations/') or
            k.lower().endswith(('.cpp','.build.cs','.h','.uplugin','.dll','.lib','.pdb','.uasset','.umap'))}
    check(actual==wanted,'Unexpected integration files in the source tree')
    check(plugin=={'SceneTroveBridge/'+k:source[UE_DIR+k] for k in UE_FILES},
          'Standalone plug-in and repository source differ')
    check(source[UE_DIR+'LICENSE']==source['LICENSE'] and
          source[UE_DIR+'BUILD.md']==source['guide/UE.md'],'Plug-in license or guide mismatch')
    check(info['ueIncluded'] is True and info['ue']==dict(file=UE_ZIP,sourcePath=UE_DIR,
          license='Apache-2.0',host='UE 5.9.0 Win64',buildId=61469031,sourceOnly=True,
          engineIncluded=False,compiledModuleIncluded=False),'Unexpected UE scope')


def check_blender(source,addon,info):
    actual={k:v for k,v in source.items() if k.casefold().startswith('integrations/blender/')}
    expected={BLENDER_DIR+n for n in BLENDER_FILES}
    check(set(actual)==expected,'Missing or unexpected Blender source files')
    check(addon=={'scenetrove_bridge/'+n:source[BLENDER_DIR+n] for n in BLENDER_FILES},
          'Blender ZIP differs from the repository')
    check(source[BLENDER_DIR+'README.md']==source['guide/Blender.md'] and
          source[BLENDER_DIR+'LICENSE-Apache-2.0']==source['LICENSE'],'Blender guide or attribution mismatch')
    check(info['blender']==dict(file='SceneTroveBlender.zip',sourcePath=BLENDER_DIR,
          license='GPL-3.0-or-later',host='Blender 5.2.3 LTS Windows',sourceIncluded=True),
          'Blender scope mismatch')


def verify(folder,expected):
    folder=folder.absolute()
    def file(k):
        p=folder/k
        check(p.is_file() and p.resolve()==p and not p.is_symlink(),'Missing or redirected file')
        return p
    sums=file('SHA256SUMS.txt')
    check(digest(sums)==expected.lower(),'Verify the SHA-256 of SHA256SUMS.txt against the release page')
    rows={}
    for row in sums.read_text('utf8').splitlines():
        value,name=row.split('  ',1)
        check(name in NAMES and name not in rows and digest(file(name))==value,'File missing or changed: '+name)
        rows[name]=value
    check(set(rows)==NAMES,'Incomplete release')
    info=json.loads(file('ReleaseManifest.json').read_bytes())
    check(info['product']=='SceneTrove' and info['version']=='1.1.0-beta.1' and info['platform']=='win-x64' and info['signed'] is False and
          info['channel']=='unsigned-beta' and info['systemInstallTested'] is False and
          info['repository']=='https://github.com/sheeepa/SceneTrove' and info['publicUpdate'] is False and info['tag']=='v1.1.0-beta.1','Unexpected release scope')
    check(info['files']=={k:v for k,v in rows.items() if k!='ReleaseManifest.json'},'Manifest drift')
    payload=json.loads(file('Payload.json').read_bytes())
    check(payload['common']==info['common']==323 and payload['installer']==rows['SceneTroveSetup.exe'] and
          payload['portable']==rows['SceneTrovePortable.zip'] and len(payload['files'])==322 and
          set(payload['portableOnly'])=={'Portable.json'},'Paired package records')
    members=contents(file('SceneTrovePortable.zip'))
    common=payload['files']
    ledger=''.join(f'{common[n]}  {n}\n' for n in sorted(common)).encode()
    check(info['payload']==payload['manifest']==sha256(ledger).hexdigest() and
          members=={**common,'Payload.sha256':info['payload'],**payload['portableOnly']} and len(members)==324,
          'Portable payload changed')
    source=contents(file('SceneTrove-1.1.0-beta.1-Source.zip'))
    check('build.py' in source and 'desktop/SceneWorker/SceneWorker.csproj' in source and 'LICENSE' in source and
          'tools/native_encoder.py' in source and len(source)==info['sourceFiles'] and
          all(not k.startswith(('Plugins/','.git/')) for k in source),'Source archive incomplete')
    check(not any(n.lower().startswith('native/') or n.lower().endswith(('.rs','.rlib','.rmeta','.crate'))
                  for n in source),'Unexpected source member')
    expected_apps={'App/SceneTrove.'+role+'.exe' for role in ('Avalonia','Mcp','PresetWorker','SceneWorker')}
    check({n for n in members if n.lower().endswith('.exe')}==expected_apps and
          sum(n.startswith('App/') for n in members)==280,'Unexpected runtime')
    check_bridge(source,contents(file(UE_ZIP)),info)
    manual=contents(file('SceneTrove-Guide.zip'))
    check({k[6:]:v for k,v in source.items() if k.startswith('guide/')}==manual and
          all(manual[k]==v for k,v in common.items() if not k.startswith('App/')),'Documentation mismatch')
    check({k:v for k,v in manual.items() if k.startswith('Notices/')}==
          contents(file('Third-Party-Notices.zip')),'Third-party notices mismatch')
    check_blender(source,contents(file('SceneTroveBlender.zip')),info)
    return len(rows),len(source)


if __name__=='__main__':
    if len(sys.argv)!=3:
        raise SystemExit('Usage: python verify_release.py DOWNLOAD_FOLDER EXPECTED_SHA256_OF_SHA256SUMS')
    n,src=verify(Path(sys.argv[1]),sys.argv[2])
    print('PASS',n,'attachments,',src,'source files. Unsigned release. No publisher authentication.')
