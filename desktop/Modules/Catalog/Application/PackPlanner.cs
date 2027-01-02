using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.Modules.Catalog.Application;

public sealed class PackPlanner(Func<string,string?>? expectedReader=null)
{
    public static PackSettings Adjust(PackSettings current, bool watch, PackOverride change)
    {
        if (change.Action=="undo")
        {
            if (current.Previous==null) throw new ReadFailure("stale_snapshot");
            return new(current.Version+1,current.Previous,null,null);
        }
        var list=current.Rules.ToList();
        var path=change.Folder;
        var action=change.Action;
        if (action=="automatic") list.RemoveAll(r=>r.Action is "split" or "merge" or "single" or "root");
        else if (action is "restore" or "show" or "resume")
        {
            var prior=action switch { "restore"=>"exclude", "show"=>"hide", _=>"pause" };
            if (list.RemoveAll(r=>r.Action==prior && r.Folder==path)==0) throw new ReadFailure("invalid_input");
        }
        else if (action is "single" or "rename" or "merge" or "split" or "root" or "exclude" or "hide" or "pause" or "type")
        {
            if (action=="merge" && change.Folder==change.Value ||
                action is "split" or "root" or "exclude" && path.Length==0 ||
                action is "rename" or "type" && (string.IsNullOrWhiteSpace(change.Value) || change.Value.Length>96 ||
                    change.Value.Any(char.IsControl) || change.Value.Contains('/') || change.Value.Contains('\\')))
                throw new ReadFailure("invalid_input");
            if (action=="single") list.RemoveAll(r=>r.Action is "merge" or "root" or "split");
            if (action is "root" or "split") list.RemoveAll(r=>r.Action=="single");
            list.RemoveAll(r=>r.Action==action && r.Folder==path);
            list.Add(change);
        }
        else if (action is not ("manual" or "watch")) throw new ReadFailure("invalid_input");
        if (list.Count>1024) throw new ReadFailure("over_budget");
        return new(current.Version+1,list.ToArray(),current.Rules,watch);
    }

    public static Dictionary<string,SourceFile[]> Group(IEnumerable<SourceFile> inputs, PackOverride[] rules)
        => Group(inputs,rules,out _);

    static Dictionary<string,SourceFile[]> Group(IEnumerable<SourceFile> inputs, PackOverride[] rules,
        out Dictionary<string,string> reasons)
    {
        var files=inputs.Where(f=>!rules.Any(r=>r.Action=="exclude" && Within(r.Folder,f.Key))).ToArray();
        var containers=files.Where(f=>Extension(f.Key) is "uplugin" or "uproject").Select(f=>Folder(f.Key))
            .ToHashSet(StringComparer.Ordinal);
        var models=files.Where(f=>Model(Extension(f.Key))).Select(f=>Folder(f.Key)).ToHashSet(StringComparer.Ordinal);
        var evidence=new PackEvidence(files,containers);
        var labels=new Dictionary<string,string>(StringComparer.Ordinal);
        reasons=labels;
        var manual=rules.Where(r=>r.Action is "split" or "root").Select(r=>r.Folder).ToHashSet();
        var merged=rules.Where(r=>r.Action=="merge").ToDictionary(r=>r.Folder,r=>r.Value);
        var pinned=rules.Where(r=>r.Action is "hide" or "pause" or "rename" or "type" or "merge")
            .Select(r=>r.Folder).Concat(merged.Values).ToHashSet(StringComparer.Ordinal);
        bool single=rules.Any(r=>r.Action=="single");

        string Assign(string key)
        {
            if (single) return "";
            var folders=Ancestors(key).ToArray();
            var container=folders.FirstOrDefault(containers.Contains);
            var content=folders.FirstOrDefault(p=>Leaf(p).Equals("Content",StringComparison.OrdinalIgnoreCase));
            var model=folders.FirstOrDefault(models.Contains);
            var baseline=container ?? (content!=null ? Folder(content) : model ??
                (key.Contains('/') ? key[..key.IndexOf('/')] : ""));
            var inferred=evidence.Select(folders,container,content);
            // Preserve explicit decisions on either side when sibling evidence changes.
            var chosen=folders.FirstOrDefault(manual.Contains);
            var fixedRoot=folders.FirstOrDefault(pinned.Contains);
            var selected=chosen ?? (fixedRoot!=null && (Within(baseline,fixedRoot) ||
                inferred!=null && Within(inferred,fixedRoot)) ? fixedRoot : inferred ?? baseline);
            if(inferred==selected)labels[selected]=evidence.Reason(selected);
            else if(container==selected)labels[selected]="ue_project";
            else if(content!=null && Folder(content)==selected)labels[selected]="content";
            else if(model==selected)labels.TryAdd(selected,"model");
            HashSet<string> visited=[];
            while (merged.TryGetValue(selected,out var target))
            {
                if (!visited.Add(selected)) throw new ReadFailure("invalid_input");
                selected=target;
            }
            return selected;
        }
        return files.GroupBy(f=>Assign(f.Key)).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
    }

    public Publication Plan(LinkedRoot root, SourceFile[] files, ManagedPack[] oldPacks, StoredAsset[] prior,
        StoredAsset[] live, PackOverride[] rules, Func<string,string> folderIdentity, Func<StoredAsset,FormatObservation?> facts)
    {
        var old = prior.GroupBy(a=>a.File.Identity).ToDictionary(g=>g.Key,g=>g.First());
        var liveIds = live.Select(a=>a.Id).ToHashSet();
        var groups = Group(files,rules,out var reasons);
        List<StoredAsset> items=[];
        List<ManagedPack> packs=[];
        List<string> changed=[];
        var contents=files.ToDictionary(f=>f.Key,StringComparer.Ordinal);
        var used=new HashSet<string>();
        bool scopeChanged=false;
        foreach(var (path,group) in groups.OrderBy(p=>p.Key,StringComparer.Ordinal))
        {
            string identity=path.Length==0 ? root.Identity : folderIdentity(path);
            var existing=oldPacks.FirstOrDefault(p=>p.Identity==identity);
            string id=existing?.Id ?? Guid.NewGuid().ToString("N");
            var applied=rules.Where(r=>r.Folder==path && (r.Identity==null || r.Identity==identity)).ToArray();
            string title=applied.LastOrDefault(r=>r.Action=="rename")?.Value ?? (path=="" ? root.Name : Leaf(path));
            bool paused=applied.Any(r=>r.Action=="pause");
            var members=new List<StoredAsset>();
            foreach (var file in group)
            {
                old.TryGetValue(file.Identity,out var before);
                var ext=Extension(file.Key);
                // A move can keep identity. Parser choice, UE object name and relative dependencies
                // may still invalidate the old measurement and preview.
                bool same=before!=null && (before.File==file ||
                    file.Sha256.Length==64 && before.File.Sha256==file.Sha256) && Extension(before.File.Key)==ext &&
                    (ext is not ("uasset" or "umap") || before.File.Key==file.Key);
                if (same && ext is "gltf" or "obj" or "fbx" or "glb")
                {
                    var dependencies=facts(before!)?.References ?? [];
                    same = Folder(file.Key)==Folder(before!.File.Key) && dependencies.All(dep =>
                        contents.TryGetValue(dep.Key,out var target) ?
                        dep.Available && string.Equals(dep.Sha256,target.Sha256,StringComparison.OrdinalIgnoreCase) : !dep.Available);
                }
                if(before!=null && liveIds.Contains(before.Id) && before.PackId!=id)scopeChanged=true;
                string key=before?.Id ?? Guid.NewGuid().ToString("N");
                if (!used.Add(key)) throw new ReadFailure("identity_conflict");
                if (paused && (!same || before?.PackId!=id)) { used.Remove(key); continue; }
                StoredAsset entry;
                if (same)
                {
                    entry=before! with {File=file,PackId=id,Name=Stem(file.Key)};
                    // A codec change requires new facts, not a new content revision or reassigned rights.
                    if (!paused && entry.Signature!=null && expectedReader?.Invoke(file.Key) is {} expected && entry.Signature!=expected)
                        entry=entry with {State="pending",Signature=null,Thumbnail=entry.Kind=="model"?entry.Thumbnail:null};
                }
                else
                {
                    var kind=InitialKind(file.Key);
                    entry=new(key,root.Id,id,(before?.Revision??0)+1,Stem(file.Key),file,kind,Selectable(kind),
                        null,null,State:ext is "bin" or "mtl" or "uproject" or "uplugin" or "uexp" or "ubulk" or "uptnl" ? "sidecar" : "pending");
                }
                if (before!=entry || !liveIds.Contains(key)) changed.Add(key);
                members.Add(entry);
            }
            if (members.Count==0) continue;
            bool hidden=applied.Any(r=>r.Action=="hide");
            // Appending a new member does not revoke permission on an existing pack.
            // Moving a member out or changing its visibility does.
            var memberIds=members.Select(a=>a.Id).ToHashSet();
            bool altered=existing==null || existing.Hidden!=hidden || existing.Paused!=paused ||
                existing.Path!=path || live.Any(a=>a.PackId==id && !memberIds.Contains(a.Id));
            scopeChanged|=existing!=null && altered;
            var generation=(existing?.Generation??0)+(altered?1:0);
            var pinned=existing?.Pinned is {} pin && members.Any(a=>a.Id==pin && prior.Any(b=>b.Id==a.Id && b.Revision==a.Revision)) ? pin : null;
            packs.Add(new(id,root.Id,title,path,identity,generation,hidden,paused,
                applied.Length>0 || rules.Any(r=>r.Action=="single" || r.Action=="merge" && r.Value==path)
                    ?"manual":reasons.GetValueOrDefault(path,"folder"),
                applied.LastOrDefault(r=>r.Action=="type")?.Value ?? "unknown",pinned));
            items.AddRange(members);
        }
        string[] missing=liveIds.Except(items.Select(i=>i.Id)).ToArray();
        bool pureAppend=missing.Length==0 && !scopeChanged && !changed.Any(liveIds.Contains);
        return new(packs.ToArray(),items.ToArray(),changed.ToArray(),missing,scopeChanged||missing.Length>0,pureAppend);
    }
}
