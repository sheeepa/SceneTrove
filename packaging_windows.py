"""Offline, per-user Windows packaging. Never launch an installer, edit the registry or provision a tool."""
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import uuid
import xml.etree.ElementTree as ET
from zipfile import ZipFile

from build import ROOT, require, icon, sha, copy
WIX='http://wixtoolset.org/schemas/v4/wxs'
BAL=WIX+'/bal'
PINS=ROOT/'packaging/windows-tools.json'

def plain(p,folder=True):
    require(p.resolve(strict=True)==p and (p.is_dir() if folder else p.is_file()),'Unexpected path')
    return p

def toolchain(tools,job):
    root=job/'Toolchain'
    root.mkdir()
    pins=json.loads(plain(PINS,False).read_bytes())
    require(pins['source']=='https://api.nuget.org/v3/index.json','unexpected feed')
    require([p['id'] for p in pins['packages']]==['wix','WixToolset.Bal.wixext'],'expected toolset')
    entries=[]
    for p in pins['packages']:
        package=p['id'].lower()
        src=plain(tools/(package+'.'+p['version']+'.nupkg'),False)
        raw=src.read_bytes()
        require(len(raw)==p['bytes'] and hashlib.sha256(raw).hexdigest()==p['sha256'],'tool archive mismatch')
        import io
        with ZipFile(io.BytesIO(raw)) as archive:
            [spec]=[n for n in archive.namelist() if n.endswith('.nuspec')]
            info=ET.fromstring(archive.read(spec)).find('{*}metadata')
            require(info.findtext('{*}id')==p['id'] and info.findtext('{*}version')==p['version'] and
                    info.findtext('{*}license')==p['license']=='MS-RL' and info.findtext('{*}authors')==pins['author'] and
                    info.find('{*}repository').get('url')==pins['sourceRepository'] and
                    info.find('{*}repository').get('commit')==pins['sourceRevision'],'tool provenance mismatch')
            prefix=str(PurePosixPath(p['entry']).parent)+'/'
            for source in archive.infolist():
                path=PurePosixPath(source.filename)
                if source.is_dir() or not source.filename.startswith(prefix):
                    continue
                require(source.filename==path.as_posix() and '..' not in path.parts and
                        not any(c in source.filename for c in (':','\\')),'bad tool entry')
                target=root/package/path
                target.parent.mkdir(exist_ok=True,parents=True)
                with archive.open(source) as r,target.open('xb') as w:
                    shutil.copyfileobj(r,w)
        entries.append(plain(root/package/p['entry'],False))
    return entries
def code(key):
    return str(uuid.uuid5(uuid.NAMESPACE_URL,'urn:community:assetlibrary:'+key)).upper()

def label(edition):
    return 'community-beta','1.1.1','Community asset library '+edition+' (x64)'

def registry_key(channel,edition):
    return 'Software\\CommunityAssetLibrary\\'+edition

def package(root,files,edition,folder):
    channel,version,title=label(edition)
    doc=ET.Element('Wix',xmlns=WIX)
    package=ET.SubElement(doc,'Package',Name=title,Manufacturer='Community',Version=version,Language='1033',
                          Scope='perUser',InstallerVersion='500',UpgradeCode=code('package/'+channel),Compressed='yes')
    ET.SubElement(package,'SummaryInformation',Description=title)
    ET.SubElement(package,'MajorUpgrade',DowngradeErrorMessage='A newer build is already installed. 已安装更高版本。',
                  Schedule='afterInstallInitialize')
    ET.SubElement(package,'MediaTemplate',EmbedCab='yes',CompressionLevel='medium')
    loc=ET.SubElement(package,'StandardDirectory',Id='LocalAppDataFolder')
    programs=ET.SubElement(loc,'Directory',Id='Programs',Name='Programs')
    vendor=ET.SubElement(programs,'Directory',Id='Channel',Name='CommunityAssetLibrary')
    product=ET.SubElement(vendor,'Directory',Id='InstallRoot',Name=edition)
    start=ET.SubElement(package,'StandardDirectory',Id='ProgramMenuFolder')
    desktop=ET.SubElement(package,'StandardDirectory',Id='DesktopFolder')
    feature=ET.SubElement(package,'Feature',Id='Application',Title=title)
    registry=registry_key(channel,edition)
    paths={'':product}
    components={}
    ids={}

    def directory(path):
        if path not in paths:
            sub,name=path.rpartition('/')[::2]
            paths[path]=ET.SubElement(directory(sub),'Directory',Id='D'+str(len(paths)),Name=name)
        return paths[path]

    def component(where,unique,group):
        entry=ET.SubElement(where,'Component',Id=unique,Guid=code(edition+'/'+unique))
        ET.SubElement(entry,'RegistryValue',Root='HKCU',Key=registry,Name=unique,Value='1',Type='integer',KeyPath='yes')
        ET.SubElement(group,'ComponentRef',Id=unique)
        return entry

    for i,path in enumerate(sorted(files)):
        parent,_,name=path.rpartition('/')
        where=directory(parent)
        if parent not in components:
            unique='C'+str(len(components))
            c=components[parent]=component(where,unique,feature)
            ET.SubElement(c,'RemoveFolder',Id='R'+unique,On='uninstall')
        serial='File'+str(i)
        ids[serial]=path
        ET.SubElement(components[parent],'File',Id=serial,Name=name,Source=str(plain(root/path,False)))
    for path,where in paths.items():
        if path not in components:
            uid='Empty'+where.get('Id')
            entry=component(where,uid,feature)
            ET.SubElement(entry,'RemoveFolder',Id='R'+uid,On='uninstall')
    ET.SubElement(components[''],'RemoveFolder',Id='RemoveChannel',Directory='Channel',On='uninstall')
    shortcut=ET.SubElement(package,'Feature',Id='DesktopLink',Title='Desktop shortcut / 桌面快捷方式',Level='1')
    ET.SubElement(shortcut,'Level',Value='0',Condition='SCENETROVEDESKTOP <> "1"')
    for group,key,where in ((feature,'Menu',start),(shortcut,'Desktop',desktop)):
        entry=component(where,'Link'+key,group)
        ET.SubElement(entry,'Shortcut',Id=key+'Entry',Name=title,Target='[InstallRoot]App\\SceneTrove.Avalonia.exe',
                      WorkingDirectory=paths['App'].get('Id'))
    ET.ElementTree(doc).write(folder/'product.wxs',encoding='utf-8',xml_declaration=True)
    return ids


def bundle(edition,folder):
    channel,version,title=label(edition)
    doc=ET.Element('Wix',{'xmlns':WIX,'xmlns:bal':BAL})
    wrapper=ET.SubElement(doc,'Bundle',Name=title,Version=version,Manufacturer='Community',Compressed='yes',
                          UpgradeCode=code('setup/'+channel))
    if channel=='community':
        icon(folder/'Product.ico')
        wrapper.set('IconSourceFile','Product.ico')
        # The standard BA displays a separate 64 px image inside its dialog.
        import struct
        raw=(folder/'Product.ico').read_bytes()
        images=[struct.unpack_from('<BBBBHHII',raw,6+16*i) for i in range(int.from_bytes(raw[4:6],'little'))]
        small,=[item for item in images if item[:2]==(64,64)]
        png=raw[small[7]:small[7]+small[6]]
        require(png.startswith(b'\x89PNG\r\n\x1a\n'),'installer mark')
        with (folder/'Product.png').open('xb') as file:file.write(png)
    ui=ET.SubElement(wrapper,'BootstrapperApplication')
    theme=ET.SubElement(ui,'bal:WixStandardBootstrapperApplication',Theme='hyperlinkLicense',LicenseUrl='',
                  SuppressOptionsUI='yes',ShowVersion='yes')
    if channel=='community': theme.set('LogoFile','Product.png')
    ET.SubElement(ui,'Payload',SourceFile=str(plain(ROOT/'release/windows/zh-CN.wxl',False)),Name='2052\\thm.wxl')
    ET.SubElement(wrapper,'Variable',Name='SceneTroveDesktop',Type='numeric',Value='0',
                  **{'bal:Overridable':'yes'})
    chain=ET.SubElement(wrapper,'Chain')
    msi=ET.SubElement(chain,'MsiPackage',SourceFile='SceneTrove.msi',Vital='yes')
    ET.SubElement(msi,'MsiProperty',Name='SCENETROVEDESKTOP',Value='[SceneTroveDesktop]')
    ET.ElementTree(doc).write(folder/'setup.wxs',encoding='utf-8',xml_declaration=True)

def create_setup(tools,output,image,files,environment):
    wix,bal=toolchain(tools,output)
    work=output/'Setup'
    work.mkdir()
    env=dict(environment,DOTNET_ROLL_FORWARD='Major',WIX_TEMP=str(work))
    def run(*args):
        subprocess.run(['dotnet',wix,*args],check=True,cwd=work,env=env)
    package(image,files,'1.1.0-beta.1-community',work)
    bundle('1.1.0-beta.1-community',work)
    run('build','product.wxs','-arch','x64','-o','SceneTrove.msi')
    run('build','setup.wxs','-arch','x64','-ext',bal,'-o','SceneTroveSetup.exe')
    copy(work/'SceneTroveSetup.exe',output/'CommunitySetup.exe')
