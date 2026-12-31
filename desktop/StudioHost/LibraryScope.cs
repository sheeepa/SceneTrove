using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.StudioHost;

internal sealed class LibraryScope(LibraryDatabase db,RootStore roots,CatalogStore catalog,ISourceFiles files)
{
    public Inventory Current(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var view=catalog.Snapshot();
        // Calls from readers, including MCP, cannot record source state or begin any writes.
        if (view.Roots.Any(root=>!files.Current(root))) throw Error("ScopeChanged");
        return view;
    }

    // The cached projection is opt-in. File transfer, model reads, proof and scan operations retain the online view.
    public Inventory Browsable(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var view=catalog.Browsable();
        if (view.Roots.Any(r=>r.Online && !files.Current(r))) throw Error("ScopeChanged");
        return view;
    }

    public bool Observed(LinkedRoot root,SourceFile input)=>root.Linked &&
        (root.Online?files.Unchanged(root,input):root.Phase=="offline");

    public bool InputsAllowed(AssetReference asset,CatalogStamp stamp,IReadOnlySet<PackKey> allowed,CancellationToken ct)
    {
        var view=Browsable(ct);
        if (stamp!=view.Stamp || stamp.LibraryId!=asset.LibraryId) return false;
        var packs=view.Packs.Where(p=>!p.Hidden && allowed.Contains(new PackKey(p.SourceId,p.Id,p.Generation.ToString())))
            .Select(p=>p.Id).ToHashSet();
        var item=view.Assets.FirstOrDefault(a=>a.Reference(stamp.LibraryId)==asset && packs.Contains(a.PackId));
        if (item==null) return false;
        var facts=catalog.Facts(item);
        if (facts==null || facts.References.Length==0) return true;
        var visible=view.Assets.Where(r=>r.SourceId==item.SourceId && packs.Contains(r.PackId))
            .ToDictionary(r=>r.File.Key,StringComparer.Ordinal);
        return facts.References.All(d=>d.Available && d.Sha256 is {Length:64} &&
            visible.TryGetValue(d.Key,out var input) && input.File.Bytes==d.Bytes &&
            string.Equals(input.File.Sha256,d.Sha256,StringComparison.OrdinalIgnoreCase) &&
            (d.OwnerKey==null || visible.ContainsKey(d.OwnerKey)));
    }

    public void CheckPreview(Inventory view,StoredAsset item)
    {
        var source=view.Roots.SingleOrDefault(r=>r.Id==item.SourceId && r.Linked) ?? throw Error("NotVisible");
        if (source.Online) { CheckEvidence(view,item); return; }
        if (source.Phase!="offline" || item.State=="pending") throw Error("NotVisible");
        foreach (var dependency in catalog.Facts(item)?.References??[])
        {
            if (!dependency.Available) continue;
            if (dependency.Sha256 is not {Length:64} ||
                !view.Assets.Any(a=>a.SourceId==item.SourceId && a.File.Key==dependency.Key &&
                    string.Equals(dependency.Sha256,a.File.Sha256,StringComparison.OrdinalIgnoreCase))) throw Error("NotVisible");
        }
    }

    public void PollPresence()
    {
        foreach (var root in roots.Roots().Where(r=>r.Linked && r.Online))
            if (!files.Current(root)) roots.Presence(root.Id,false,root.Revision);
    }

    public void CheckEvidence(Inventory view,StoredAsset item)
    {
        var source=view.Roots.SingleOrDefault(s=>s.Id==item.SourceId);
        if (source==null || !files.Unchanged(source,item.File)) throw Error("NotVisible");
        var facts=catalog.Facts(item);
        if (facts==null || facts.References.Length==0) return;
        var members=view.Assets.Where(a=>a.SourceId==item.SourceId).ToDictionary(a=>a.File.Key,StringComparer.Ordinal);
        foreach(var reference in facts.References.Where(d=>d.Available))
            if (!members.TryGetValue(reference.Key,out var dependency) || !files.Unchanged(source,dependency.File) ||
                !string.Equals(reference.Sha256,dependency.File.Sha256,StringComparison.OrdinalIgnoreCase))
                throw Error("NotVisible");
    }

    public void Verify(CatalogStamp stamp,CancellationToken ct)
    {
        if (Current(ct).Stamp!=stamp) throw Error("ScopeChanged");
    }

    public StoredAsset Resolve(string id,CancellationToken ct)
    {
        var view=Current(ct);
        return view.Assets.FirstOrDefault(a=>a.Id==id) ?? throw Error("NotVisible");
    }

    public LinkedRoot Root(string id,long? revision=null,bool active=true)
    {
        var root=roots.Roots().SingleOrDefault(r=>r.Id==id) ?? throw Error("NotVisible");
        if (revision!=null && root.Revision!=revision) throw Error("RevisionConflict");
        if (active && (!root.Online || !files.Current(root))) throw Error("NotVisible");
        return root;
    }

    RelationProjection? projection;
    internal RelationProjection RelationRows => projection ??= new(db);
    public LinkedRoot[] BoundRoots() => roots.Roots().Where(r=>r.Linked).ToArray();
    public CatalogStamp Stamp => db.Stamp;

    public static CoreError Error(string code)
    {
        bool en=System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="en";
        string message=code switch
        {
            "NotVisible" => en?"The item is unavailable. Check its source.":"物件已不可见，请核对来源。",
            "ListExpired" or "RevisionConflict" or "ScopeChanged" => en?"The library changed. Refresh this view.":"资料已变化，请刷新核对。",
            "Busy" => en?"A job is active. Please wait or pause it.":"已有任务在运行，请稍候或先暂停。",
            "OperationMismatch" => en?"The operation no longer matches. Review the receipt.":"操作与原记录不符，请核对回执。",
            "InvalidInput" => en?"Check your values and the current selection.":"请检查输入与所选范围。",
            "Blocked" => en?"The source could not be verified. Check permissions and free space.":"无法核实来源，请核对权限与可用空间。",
            _ => en?"The action is unavailable for this library.":"此资料库暂不支持该操作。"
        };
        return new(code,message);
    }
    public static CoreError Map(ReadFailure e) => Error(e.Code switch
    {
        "not_available" or "offline"=>"NotVisible", "stale_snapshot" or "stale_lease"=>"RevisionConflict",
        "operation_mismatch"=>"OperationMismatch", "invalid_input"=>"InvalidInput","busy"=>"Busy", _=>"Blocked"
    });
}
