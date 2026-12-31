# SPDX-License-Identifier: GPL-3.0-or-later
# Original code under Apache-2.0. See NOTICE and LICENSE-Apache-2.0.
"""SceneTrove exchange for a dedicated Blender asset file. No network or startup hooks."""
bl_info = {
    "name": "SceneTrove · 拾景", "author": "SceneTrove", "version": (1, 0, 0),
    "blender": (4, 3, 0), "location": "File > Import, Asset Browser",
    "category": "Import-Export",
}

import hashlib
import json
import os
import re
import stat
import struct
import time
import uuid
from pathlib import Path

import bpy
from bpy.props import StringProperty
from bpy_extras.io_utils import ImportHelper

_SESSION = uuid.uuid4().hex
_GLB_HEADER = (b"glTF", 2)
_ID = re.compile("[a-f0-9]{32}")
_SHA = re.compile("[a-fA-F0-9]{64}")


def check(ok, message):
    if not ok:
        raise ValueError(message)


def plain(path, folder=False):
    p = Path(path)
    check(p.is_absolute() and '..' not in p.parts and not str(p).startswith('\\\\'), "Local absolute path required")
    for item in [*reversed(p.parents), p]:
        s = item.lstat()
        check(not getattr(s, 'st_file_attributes', 0) & 0x441400 and not stat.S_ISLNK(s.st_mode),
              "Redirected or offline path")
        if item == p and not folder:
            check(stat.S_ISREG(s.st_mode) and s.st_nlink == 1, "Expected one regular file")
        else:
            check(stat.S_ISDIR(s.st_mode), "Expected a directory")
    return p


def read(file, limit):
    p = plain(file)
    before = p.stat()
    check(0 < before.st_size <= limit, "Input size outside budget")
    with p.open('rb') as f:
        check(os.path.samestat(before, os.fstat(f.fileno())), "Source replaced")
        result = f.read(limit + 1)
    check(len(result) == before.st_size and os.path.samestat(before, p.stat())
          and p.stat().st_mtime_ns == before.st_mtime_ns, "Source changed")
    return result


def digest(data):
    return hashlib.sha256(data).hexdigest()


def file_hash(path):
    with plain(path).open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def decode(data):
    def unique(pairs):
        value = dict(pairs)
        check(len(value) == len(pairs), "Repeated JSON field")
        return value
    return json.loads(data, object_pairs_hook=unique)


def encode(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'), allow_nan=False).encode()


def write_new(path, data):
    plain(path.parent, True)
    with path.open('xb') as f:
        f.write(data)
        f.flush()
        os.fsync(f.fileno())
    check(file_hash(path) == digest(data), "Write verification failed")


def validate_asset(ext, data):
    if ext == '.png':
        check(data[:8] == b'\x89PNG\r\n\x1a\n' and data[12:16] == b'IHDR' and
              data.endswith(b'\0\0\0\0IEND\xaeB\x60\x82'), "Invalid PNG")
        width, height = struct.unpack_from('>II', data, 16)
        check(0 < width <= 8192 and 0 < height <= 8192 and width*height <= 16777216, "Image budget")
        return
    check(ext == '.glb' and len(data) > 20, "Use a self-contained GLB or PNG")
    magic, version, total, size, tag = struct.unpack_from('<4sIII4s', data)
    check((magic, version) == _GLB_HEADER and total == len(data) and tag == b'JSON' and
          0 < size <= min(4 << 20, total-28), "Invalid GLB")
    doc = decode(data[20:20+size])
    check(doc['asset']['version'] == '2.0' and len(doc['buffers']) == 1 and
          len(doc['meshes']) == 1 and len(doc['nodes']) == 1 and doc['nodes'][0].get('mesh') == 0
          and not any(doc.get(k) for k in ('animations', 'skins', 'cameras', 'extensionsUsed', 'extensionsRequired')),
          "Only a single static mesh is supported")
    check(not any(k in doc['nodes'][0] for k in ('matrix','translation','scale','rotation')),
          "Apply object transforms before exchange")
    def safe(value):
        if isinstance(value, dict):
            check(not {'uri','extensions','extras'}.intersection(value), "External or extended data unsupported")
            for v in value.values():
                safe(v)
        elif isinstance(value, list):
            for v in value:
                safe(v)
    safe(doc)
    n, kind = struct.unpack_from('<I4s', data, 20+size)
    check(kind == b'BIN\0' and n+size+28 == total and n-3 <= doc['buffers'][0]['byteLength'] <= n,
          "Invalid GLB buffer")
    check(len(doc.get('images', [])) <= 16 and sum(a['count'] for a in doc['accessors']) <= 6000000,
          "Mesh budget")
    for image in doc.get('images', []):
        view = doc['bufferViews'][image['bufferView']]
        start = view.get('byteOffset', 0)
        end = start+view['byteLength']
        check(image['mimeType'] == 'image/png' and view['buffer'] == 0 and 0 <= start < end <= n,
              "Expected a packed PNG")
        validate_asset('.png', data[28+size+start:28+size+end])


# A registration lives only for this open file. No connection grants permission to import.
_LIVE = None


def disconnect():
    global _LIVE
    if _LIVE is not None:
        _, lease, _, _, _ = _LIVE
        _LIVE = None
        lease.close()


def connect(directory):
    import msvcrt
    global _LIVE
    file, project_id = project()
    check(_LIVE is None and os.name == 'nt' and tuple(bpy.app.version[:3]) == (5,2,3),
          "Close the existing connection or check this Blender version")
    parent = plain(Path(directory), True)
    check(parent != file.parent and file not in parent.parents, "Select a separate exchange directory")
    sid=uuid.uuid4().hex
    folder=parent/('SceneTroveSession-'+sid)
    folder.mkdir()
    plain(folder, True)
    peer=dict(Protocol=1,Host='blender',Version='5.2.3',Session=sid,Project=project_id,Name=file.name,
              Preset='static-glb-png')
    lease=(folder/'session.lock').open('x+b',buffering=0)
    try:
        lease.write(('1'+sid).encode('ascii'))
        os.fsync(lease.fileno())
        lease.seek(0)
        msvcrt.locking(lease.fileno(),msvcrt.LK_NBLCK,1)
        write_new(folder/'session.json',encode(peer))
        _LIVE=(folder,lease,peer,_SESSION,file)
        return sid
    except BaseException:
        lease.close()
        raise


def verify_destination(path, body):
    if body['Format']==1:
        check('Binding' not in body and not path.parent.parent.name.startswith('SceneTroveSession-'),
              "A connected transfer requires a matching destination")
        return
    check(body['Format']==2 and _LIVE is not None, "The selected receiver is disconnected")
    folder, lease, descriptor, session, target = _LIVE
    file,identity=project()
    binding=body.get('Binding')
    check(isinstance(binding,dict) and set(binding)=={'Endpoint','ExpiresUtc'} and
          binding['Endpoint']==descriptor and target==file and session==_SESSION and descriptor['Project']==identity
          and not lease.closed and os.path.samestat(plain(folder/'session.lock').stat(),os.fstat(lease.fileno()))
          and read(folder/'session.json',2048)==encode(descriptor) and
          path.parent==folder/('Archive-'+body['Id']) and type(binding['ExpiresUtc']) is int and
          0<binding['ExpiresUtc']-time.time()<=300,
          "The session, project or approved transfer changed or expired")


def archive(manifest):
    path = plain(manifest)
    check(path.name == 'SceneTroveArchive.json', "Select the original SceneTrove archive manifest")
    data = read(path, 4 << 20)
    seal = digest(data)
    check(read(path.parent/'SHA256SUMS.txt', 256) == (seal+'  '+path.name+'\n').encode(), "Changed manifest")
    body = decode(data)
    verify_destination(path,body)
    check(_ID.fullmatch(body['Id']) and _ID.fullmatch(body['LibraryId'])
          and 1 <= len(body['Files']) <= 32, "Invalid archive or batch limit")
    rows = []
    total = 0
    seen = set()
    for member in body['Files']:
        ref = member['Asset']
        key = member['Name'].split('/')
        check(member['Selected'] is True and not member['Needs'] and len(key) >= 2 and _ID.fullmatch(key[0])
              and all(k and k not in ('.','..') and not k.endswith((' ','.')) and not re.search(r'[\\:*?"<>|\x00-\x1f]',k)
                      and not getattr(os.path, 'isreserved', lambda x: Path(x).is_reserved())(k) for k in key), "Unapproved dependency or unsafe component")
        check(ref['LibraryId'] == body['LibraryId'] and _ID.fullmatch(ref['AssetId'])
              and re.fullmatch('[1-9][0-9]{0,18}', ref['Revision']) and _SHA.fullmatch(member['Rights'])
              and ref['AssetId'] not in seen and member['Name'].casefold() not in seen, "Invalid source identity")
        seen.update([ref['AssetId'],member['Name'].casefold()])
        file = path.parent.joinpath('Files', *key)
        total += member['Bytes']
        check(total <= 128 << 20 and 0 < member['Bytes'] <= 64 << 20, "Batch size exceeded")
        content = read(file, member['Bytes'])
        check(len(content) == member['Bytes'] and digest(content) == member['Sha256'].lower(), "Changed payload")
        ext = file.suffix.lower()
        validate_asset(ext, content)
        rows.append(dict(source=ref, sha256=digest(content), rights=member['Rights'], ext=ext,
                         name=file.stem, data=content))
    return body['Id'], seal, rows


def project():
    check(bpy.data.is_saved and bpy.data.filepath, "Save a dedicated empty asset file first")
    path = plain(bpy.data.filepath)
    check(path.suffix.lower()=='.blend' and not bpy.data.libraries and not bpy.data.is_dirty,
          "Resolve unsaved edits or linked libraries first")
    return path, digest(os.path.normcase(str(path)).encode())


def collection(ext):
    return bpy.data.images if ext == '.png' else bpy.data.objects


def lookup(key):
    matches = [v for pool in (bpy.data.objects,bpy.data.images) for v in pool if v.get('scenetrove_key') == key]
    check(len(matches) <= 1, "Ambiguous identity")
    return matches[0] if matches else None


def state(item):
    if isinstance(item,bpy.types.Image):
        check(item.packed_file is not None and not item.is_dirty and item.size[0]>0, "Edited or missing image")
        return dict(kind='image', size=list(item.size), packed=digest(item.packed_file.data))
    check(item.type=='MESH' and not item.users_collection and not item.modifiers and not item.animation_data,
          "Modified or referenced object")
    mesh = item.data
    layers = []
    for mat in mesh.materials:
        check(mat is not None and mat.use_nodes, "Missing material")
        textures = [state(n.image) for n in mat.node_tree.nodes if n.type=='TEX_IMAGE' and n.image]
        layers.append(dict(name=mat.name,textures=textures))
    shape = hashlib.sha256()
    for v in mesh.vertices:
        shape.update(struct.pack('<fff',*v.co))
    for t in mesh.polygons:
        shape.update(struct.pack('<II',len(t.vertices),t.material_index))
        for i in t.vertices:
            shape.update(struct.pack('<I',i))
    return dict(kind='mesh', vertices=len(mesh.vertices), faces=len(mesh.polygons),
                geometry=shape.hexdigest(), materials=layers)


def confirm(item, entry):
    check(item is not None and item.name == entry['object'] and item.get('scenetrove_owner') == entry['owner']
          and item.get('scenetrove_sha') == entry['sha256'] and item.get('scenetrove_source') == encode(entry['source']).decode()
          and item.asset_data and state(item) == entry['facts'], "Object unavailable or modified")
    return item


def plan(manifest):
    file, target = project()
    operation, seal, rows = archive(manifest)
    plan_rows = []
    for row in rows:
        key = row['source']['LibraryId']+'/'+row['source']['AssetId']
        item = lookup(key)
        name = row['name']
        check(len(name.encode()) <= 60 and name.strip() and not any(ord(c)<32 for c in name), "Invalid name")
        check(not any(x['name'].casefold()==name.casefold() and x['ext']==row['ext'] for x in plan_rows),
              "Name collision within batch")
        check(not collection(row['ext']).get(name) or collection(row['ext']).get(name)==item, "Name conflict")
        if item:
            previous=verify(item['scenetrove_owner'])
            check(any(e['key']==key and e['owner']==item['scenetrove_owner'] and e['action']=='create'
                      for e in previous['items']),"Missing original delivery evidence")
            check(item.name == name and item.get('scenetrove_sha') == row['sha256'] and
                  item.get('scenetrove_source') == encode(row['source']).decode() and item.get('scenetrove_rights') == row['rights']
                  and digest(encode(state(item))) == item.get('scenetrove_state') and item.asset_data, "Revision or target changed")
        plan_rows.append(dict(key=key,name=name,ext=row['ext'],action='reuse' if item else 'create'))
    check(not bpy.context.scene.objects, "Use a dedicated file without scene objects")
    return dict(operation=operation, manifest=seal, session=_SESSION, project=target,
                before=file_hash(file), items=plan_rows)

def _receive(path, row, operation, key):
    old_objects = set(bpy.data.objects)
    old_images = set(bpy.data.images)
    if row['ext']=='.png':
        item = bpy.data.images.load(str(path), check_existing=False)
        item.pack()
        item.filepath_raw = '//'+row['name']+'.png'
    else:
        result = bpy.ops.import_scene.gltf(filepath=str(path), import_pack_images=True, merge_vertices=False)
        created = set(bpy.data.objects)-old_objects
        check(result == {'FINISHED'} and len(created) == 1, "Native GLB import failed")
        item, = created
        check(item.type=='MESH' and item.data.polygons, "Expected mesh")
        for parent in list(item.users_collection):
            parent.objects.unlink(item)
        for image in set(bpy.data.images)-old_images:
            if not image.packed_file:
                image.pack()
            check(image.packed_file is not None, "Missing dependent image")
            image.filepath_raw = '//'+image.name
    item.name = row['name']
    check(item.name == row['name'], "Native name conflict")
    item.asset_mark()
    item.use_fake_user = True
    item['scenetrove_owner'] = operation
    item['scenetrove_key'] = key
    item['scenetrove_sha'] = row['sha256']
    item['scenetrove_rights'] = row['rights']
    item['scenetrove_source'] = encode(row['source']).decode()
    item['scenetrove_state'] = digest(encode(state(item)))
    return item


def history(file):
    root = file.parent/(file.name+'.scenetrove')
    if not root.exists():
        root.mkdir()
    return plain(root, True)


def lock_file(file):
    # Windows denies a second writer. The lock is held through verification and save.
    import msvcrt
    lock=history(file)/'writer.lock'
    if os.path.lexists(lock):
        plain(lock)
    f = lock.open('a+b')
    try:
        plain(Path(f.name))
        f.seek(0)
        msvcrt.locking(f.fileno(), msvcrt.LK_NBLCK, 1)
        return f
    except Exception:
        f.close()
        raise


def journal(file, operation):
    check(_ID.fullmatch(operation), "Invalid operation")
    return history(file)/operation


def receipt(file, operation):
    root = plain(journal(file,operation), True)
    doc = decode(read(root/'receipt.json', 1 << 20))
    check(doc['operation']==operation and doc['project']==project()[1] and doc['version']==1 and
          doc['host']=='blender' and len(doc['items']) in range(1,33), "Incorrect receipt")
    check(doc['saved']==file_hash(file), "Saved file changed; inspect manually")
    if any(i['action']=='create' for i in doc['items']):
        check(bpy.context.scene.get('scenetrove_op_'+operation)==digest(encode(doc['items'])), "Unbound receipt")
    else:
        check(all(i['action']=='reuse' and i['owner']!=operation for i in doc['items']), "Invalid reuse")
    return doc


def verify(operation):
    file,_ = project()
    doc = receipt(file,operation)
    for entry in doc['items']:
        confirm(lookup(entry['key']),entry)
    return doc


def locate(operation):
    doc = verify(operation)
    items = [lookup(entry['key']) for entry in doc['items']]
    if not bpy.app.background:
        for area in bpy.context.screen.areas:
            if area.type=='PROPERTIES':
                with bpy.context.temp_override(area=area):
                    area.spaces.active.pin_id = items[0]
                    area.spaces.active.use_pin_id = True
                break
    return [item.name for item in items]


def _save(file, before):
    check(Path(bpy.data.filepath)==file and file_hash(file)==before and not bpy.context.scene.objects,
          "File changed or scene no longer empty")
    check(bpy.ops.wm.save_as_mainfile(filepath=str(file), check_existing=False, relative_remap=False)=={'FINISHED'},
          "Save failed. Reopen and reconcile before retrying")
    return file_hash(file)


def apply(manifest, approved):
    file,target = project()
    with lock_file(file):
        check(approved['session']==_SESSION and target==approved['project'], "Session changed")
        root = journal(file,approved['operation'])
        if root.exists():
            verify_destination(plain(manifest),decode(read(manifest,4<<20)))
            prior = verify(approved['operation'])
            check(prior['manifest']==approved['manifest'] and
                  digest(read(manifest,4<<20))==prior['manifest'], "Operation identity changed")
            return prior
        check(plan(manifest)==approved, "Review is stale")
        operation, seal, rows = archive(manifest)
        check(operation==approved['operation'] and seal==approved['manifest'], "Manifest changed")
        root.mkdir()
        write_new(root/'intent.json',encode(approved))
        # An interrupted operation retains the intent. No automatic replay on an unknown outcome.
        entries=[]
        for index,(step,row) in enumerate(zip(approved['items'],rows,strict=True)):
            if step['action']=='create':
                local = root/(str(index)+row['ext'])
                write_new(local,row['data'])
                item = _receive(local,row,operation,step['key'])
            else:
                item = lookup(step['key'])
            entries.append(dict(key=step['key'],object=item.name,owner=item['scenetrove_owner'],action=step['action'],
                source=row['source'],sha256=row['sha256'],facts=state(item),format=row['ext'][1:]))
        if any(r['action']=='create' for r in entries):
            bpy.context.scene['scenetrove_op_'+operation]=digest(encode(entries))
            saved=_save(file,approved['before'])
        else:
            saved=file_hash(file)
            check(saved==approved['before'],"Target changed")
        doc=dict(version=1,project=target,operation=operation,host='blender',host_version=bpy.app.version_string,
                 manifest=seal,saved=saved,items=entries,verified_utc=int(time.time()),event='saved')
        write_new(root/'receipt.json',encode(doc))
        return verify(operation)


def reconcile(operation):
    file, target = project()
    with lock_file(file):
        doc=verify(operation)
        root=journal(file,operation)
        intent=decode(read(root/'intent.json',1<<20))
        check(_SESSION!=intent['session'] and intent['project']==target, "Reopen before proving independence")
        path=root/'reopened.json'
        if not path.exists():
            write_new(path,encode(dict(doc,event='reopened',verified_utc=int(time.time()))))
        return doc


def return_selected(operation, keys, output):
    # Take data from reopened native objects, never copy a file from the delivery folder.
    file,_ = project()
    with lock_file(file):
        doc=verify(operation)
        chosen=[e for e in doc['items'] if e['key'] in keys]
        check(len(chosen)==len(keys)>0 and len(set(keys))==len(keys), "Selection changed")
        check(not output.exists() and output.is_absolute(), "New output folder required")
        plain(output.parent,True)
        output.mkdir()
        result=[]
        for entry in chosen:
            item=confirm(lookup(entry['key']),entry)
            if entry['format']=='png':
                out=output/(item.name+'.png')
                write_new(out,bytes(item.packed_file.data))
                check(file_hash(out)==entry['sha256'], "Image changed")
            else:
                out=output/(item.name+'.glb')
                # A temporary scene only for the native exporter. No user scene or file is saved.
                export=bpy.data.scenes.new('SceneTrove temporary export')
                try:
                    export.collection.objects.link(item)
                    layer=export.view_layers[0]
                    with bpy.context.temp_override(scene=export,view_layer=layer):
                        result_code=bpy.ops.export_scene.gltf(filepath=str(out),check_existing=True,
                            export_format='GLB',use_active_scene=True,export_animations=False,export_extras=False,
                            export_cameras=False,export_lights=False,export_image_format='AUTO')
                    check(result_code=={'FINISHED'}, "Native GLB export failed")
                    validate_asset('.glb',read(out,64<<20))
                finally:
                    bpy.data.scenes.remove(export)
            result.append(dict(source=entry['source'],name=out.name,sha256=file_hash(out)))
        check(file_hash(file)==doc['saved'], "Host file changed")
        write_new(journal(file,operation)/('return-'+uuid.uuid4().hex+'.json'),encode(result))
        return result


def withdraw(operation):
    file,_=project()
    with lock_file(file):
        doc=verify(operation)
        root=journal(file,operation)
        check(not (root/'undo-intent.json').exists(),"Undo already started")
        fresh=[]
        for row in doc['items']:
            item=confirm(lookup(row['key']),row)
            if row['owner']==operation and row['action']=='create':
                check(item.users==int(item.use_fake_user) and not item.library and
                      (row['format']=='png' or item.data.users==1), "Object referenced")
                fresh.append(item)
        if not fresh:
            return 0
        write_new(root/'undo-intent.json',encode(dict(operation=operation,saved=doc['saved'])))
        for item in fresh:
            if isinstance(item,bpy.types.Object):
                bpy.data.objects.remove(item,do_unlink=True)
            else:
                bpy.data.images.remove(item,do_unlink=True)
        del bpy.context.scene['scenetrove_op_'+operation]
        saved=_save(file,doc['saved'])
        write_new(root/'withdrawn.json',encode(dict(operation=operation,saved=saved,count=len(fresh))))
        return len(fresh)


class SCENETROVE_OT_connect(bpy.types.Operator):
    bl_idname = "scenetrove.connect"
    bl_label = "连接拾景 · Connect to SceneTrove"
    directory: StringProperty(subtype='DIR_PATH', options={'SKIP_SAVE'})

    def invoke(self,context,event):
        context.window_manager.fileselect_add(self)
        return {'RUNNING_MODAL'}

    def execute(self,context):
        try:
            return bpy.ops.scenetrove.confirm_link('INVOKE_DEFAULT',directory=self.directory,session=_SESSION,
                file=str(project()[0]))
        except Exception as error:
            self.report({'ERROR'},str(error))
            return {'CANCELLED'}


class SCENETROVE_OT_confirm_link(bpy.types.Operator):
    bl_idname = "scenetrove.confirm_link"
    bl_label = "确认交换目录 · Confirm exchange directory"
    directory: StringProperty(options={'HIDDEN','SKIP_SAVE'})
    session: StringProperty(options={'HIDDEN','SKIP_SAVE'})
    file: StringProperty(options={'HIDDEN','SKIP_SAVE'})

    def invoke(self,context,event):
        return context.window_manager.invoke_props_dialog(self,width=560)

    def draw(self,context):
        self.layout.label(text=self.file)
        self.layout.label(text=self.directory)
        self.layout.label(text="仅公布当前工程和接收能力，导入另行确认。")
        self.layout.label(text="Advertise this project for this session. Confirm each import separately.")

    def execute(self,context):
        try:
            check(self.session==_SESSION and self.file==str(project()[0]),"Project changed")
            key=connect(Path(self.directory))
            self.report({'INFO'},"拾景 · SceneTrove "+key[:8])
            return {'FINISHED'}
        except Exception as error:
            self.report({'ERROR'},str(error))
            return {'CANCELLED'}


class SCENETROVE_OT_disconnect(bpy.types.Operator):
    bl_idname = "scenetrove.disconnect"
    bl_label = "断开拾景 · Disconnect SceneTrove"

    def execute(self,context):
        disconnect()
        return {'FINISHED'}


class SCENETROVE_OT_receive(bpy.types.Operator, ImportHelper):
    bl_idname = "scenetrove.receive"
    bl_label = "拾景 · SceneTrove — Receive approved assets"
    filename_ext = ".json"
    filter_glob: StringProperty(default="SceneTroveArchive.json", options={'HIDDEN'})

    def invoke(self,context,event):
        if _LIVE is not None:
            self.filepath=str(_LIVE[0])+os.sep
        return ImportHelper.invoke(self,context,event)

    def execute(self, context):
        try:
            preview=plan(Path(self.filepath))
            return bpy.ops.scenetrove.confirm('INVOKE_DEFAULT',filepath=self.filepath,
                                           reviewed=encode(preview).decode())
        except Exception as e:
            self.report({'ERROR'},str(e))
            return {'CANCELLED'}


class SCENETROVE_OT_confirm(bpy.types.Operator):
    bl_idname = "scenetrove.confirm"
    bl_label = "确认导入并保存 · Import and save"
    filepath: StringProperty(options={'HIDDEN','SKIP_SAVE'})
    reviewed: StringProperty(options={'HIDDEN','SKIP_SAVE'})

    def invoke(self,context,event):
        return context.window_manager.invoke_props_dialog(self,width=470)

    def draw(self,context):
        self.layout.label(text=Path(bpy.data.filepath).name)
        for row in decode(self.reviewed)['items']:
            self.layout.label(text=row['action']+' · '+row['name']+row['ext'])

    def execute(self,context):
        try:
            doc=apply(Path(self.filepath),decode(self.reviewed))
            locate(doc['operation'])
            self.report({'INFO'},'Asset Browser · '+doc['operation'])
            return {'FINISHED'}
        except Exception as e:
            self.report({'ERROR'},str(e))
            return {'CANCELLED'}


class SCENETROVE_OT_asset(bpy.types.Operator):
    bl_idname = "scenetrove.asset"
    bl_label = "拾景 · SceneTrove — Selected assets"
    action: bpy.props.EnumProperty(items=[('send','添加到拾景 · Export selection',''),
        ('verify','定位与回读 · Locate and verify',''),('undo','撤回本次新增 · Withdraw batch','')])
    operation: StringProperty(options={'HIDDEN','SKIP_SAVE'})
    selection: StringProperty(options={'HIDDEN','SKIP_SAVE'})

    def invoke(self,context,event):
        try:
            assets=[r.local_id for r in context.selected_assets]
            check(assets and all(a and a.get('scenetrove_owner') for a in assets),'Select local SceneTrove assets')
            ids={a['scenetrove_owner'] for a in assets}
            check(len(ids)==1,'Select a single delivery')
            self.operation=ids.pop()
            self.selection=encode([a['scenetrove_key'] for a in assets]).decode()
            return context.window_manager.invoke_props_dialog(self,width=480)
        except Exception as e:
            self.report({'ERROR'},str(e))
            return {'CANCELLED'}

    def draw(self,context):
        self.layout.label(text=Path(bpy.data.filepath).name+' · '+self.operation)
        if self.action=='undo':
            self.layout.label(text='撤回此批次全部未改新增项并保存 / Withdraw this batch and save')
        elif self.action=='send':
            self.layout.label(text='导出到新目录，在拾景中确认收集 / Export to a new folder for collection')
        else:
            self.layout.label(text='重新核实此批次 / Verify the saved batch')

    def execute(self,context):
        try:
            if self.action=='undo':
                message=str(withdraw(self.operation))+' removed'
            elif self.action=='send':
                folder=Path(bpy.data.filepath).parent/('Return-'+uuid.uuid4().hex)
                return_selected(self.operation,decode(self.selection),folder)
                message=str(folder)
            else:
                reconcile(self.operation)
                message=', '.join(locate(self.operation))
            self.report({'INFO'},message)
            return {'FINISHED'}
        except Exception as e:
            self.report({'ERROR'},str(e))
            return {'CANCELLED'}


def _import(self,context):
    self.layout.operator(SCENETROVE_OT_receive.bl_idname)
    if _LIVE is None:
        self.layout.operator(SCENETROVE_OT_connect.bl_idname)
    else:
        self.layout.operator(SCENETROVE_OT_disconnect.bl_idname,text="断开拾景 · Disconnect "+_LIVE[2]['Session'][:8])


def _assets(self,context):
    if getattr(context,'selected_assets',None):
        for action,title in [('send','添加到拾景 · Export to SceneTrove'),('verify','拾景 · Verify'),
                             ('undo','拾景 · Withdraw batch')]:
            self.layout.operator(SCENETROVE_OT_asset.bl_idname,text=title).action=action


classes=(SCENETROVE_OT_connect,SCENETROVE_OT_confirm_link,SCENETROVE_OT_disconnect,SCENETROVE_OT_receive,SCENETROVE_OT_confirm,SCENETROVE_OT_asset)


@bpy.app.handlers.persistent
def _new_session(_):
    global _SESSION
    disconnect()
    _SESSION=uuid.uuid4().hex


def register():
    _new_session(None)
    bpy.app.handlers.load_post.append(_new_session)
    for cls in classes:
        bpy.utils.register_class(cls)
    bpy.types.TOPBAR_MT_file_import.append(_import)
    bpy.types.ASSETBROWSER_MT_context_menu.append(_assets)


def unregister():
    disconnect()
    bpy.app.handlers.load_post.remove(_new_session)
    bpy.types.ASSETBROWSER_MT_context_menu.remove(_assets)
    bpy.types.TOPBAR_MT_file_import.remove(_import)
    for cls in reversed(classes):
        bpy.utils.unregister_class(cls)
