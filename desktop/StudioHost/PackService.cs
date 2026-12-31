using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Modules.Catalog.Application;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Preview.Application;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;
using static SceneTrove.StudioHost.LibraryScope;

namespace SceneTrove.StudioHost;

internal sealed class PackService(LibraryScope scope,RootStore roots,CatalogStore catalog,SelectionStore selection,
    CatalogQueries queries,ScanService scans,RootChanges changes,LocalSources files,Func<byte[][],byte[]> contactSheet) : IPacks
{
    public Action? AdvanceJobs { get; set; }
    public Task<PackList> PacksAsync(CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        var locations=view.Roots.ToDictionary(r=>r.Id);
        var groups=view.Assets.ToLookup(a=>a.PackId);
        var records=view.Packs.OrderBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ThenBy(p=>p.Id,StringComparer.Ordinal)
            .Select(p=>
            {
                var group=groups[p.Id];
                var counts=group.GroupBy(a=>a.Kind).ToDictionary(g=>g.Key,g=>g.Count());
                return new Pack(p.SourceId,counts.GetValueOrDefault("staticMesh"),counts.GetValueOrDefault("blueprint"),
                    group.Count(a=>a.Thumbnail!=null),view.Stamp.CatalogRev,p.Pinned!=null,p.Id,p.Path,p.Name,
                    p.Generation.ToString(),p.Reason,false,group.Count(),counts,p.Category,p.Hidden,p.Paused,
                    locations[p.SourceId].Online?null:locations[p.SourceId].LastCheckedUtc);
            }).ToArray();
        return Task.FromResult(new PackList(view.Stamp.ScopeEpoch,view.Stamp.CatalogRev,records));
    }

    public Task<PackLocation> ContainingAsync(string assetId,CancellationToken ct) =>
        Task.FromResult(new PackLocation(scope.Browsable(ct).Assets.FirstOrDefault(a=>a.Id==assetId)?.PackId ??
            throw Error("NotVisible")));

    public Task<DirectoryPage> PackFoldersAsync(PackScope pack,string? sourceId,string? folder,bool objectsOnly,
        CancellationToken ct)=>Task.FromResult(queries.Folders(pack,sourceId,folder,objectsOnly,ct));

    static ManagedPack Resolve(Inventory view, Pack item) =>
        view.Packs.SingleOrDefault(p=>p.Id==item.PackId && p.SourceId==item.SourceId &&
            p.Generation.ToString()==item.Generation) ?? throw Error("ScopeChanged");

    public Task<Cover> CoverAsync(PackList snapshot,Pack item,CancellationToken ct) => Task.Run(() =>
    {
        var view=scope.Browsable(ct);
        if (view.Stamp.CatalogRev!=snapshot.CatalogRev || view.Stamp.ScopeEpoch!=snapshot.ScopeEpoch)
            throw Error("ScopeChanged");
        var pack=Resolve(view,item);
        var (origin,digests)=CoverChoice.Pick(pack,view.Assets);
        var members=view.Assets.Where(a=>a.PackId==pack.Id && a.Thumbnail!=null && digests.Contains(a.Thumbnail))
            .GroupBy(a=>a.Thumbnail).Select(g=>g.First()).ToArray();
        foreach (var entry in members) scope.CheckPreview(view,entry);
        var images=digests.Select(catalog.Thumbnail).Where(p=>p.Length>0).ToArray();
        byte[] png=images.Length switch {0=>[],1=>images[0],_=>contactSheet(images)};
        scope.Verify(view.Stamp,ct);
        foreach (var entry in members) scope.CheckPreview(view,entry);
        return new Cover(origin,false,png);
    },ct);

    public Task PinAsync(Pack item,Asset? asset,string operation,CancellationToken ct)
    {
        var view=scope.Current(ct);
        var pack=Resolve(view,item);
        var file=asset==null?null:scope.Resolve(asset.AssetId,ct);
        if (item.Revision!=view.Stamp.CatalogRev || file?.Revision.ToString()!=asset?.Rev) throw Error("RevisionConflict");
        catalog.PinCover(pack,file,view.Stamp,operation);
        return Task.CompletedTask;
    }

    public Task<PackPanel> ManagePacksAsync(string source,CancellationToken ct)
    {
        var view=scope.Current(ct);
        var root=scope.Root(source);
        var rules=catalog.Settings(source);
        var folders=view.Assets.Where(a=>a.SourceId==source).SelectMany(a=>Ancestors(a.File.Key))
            .Where(p=>p.Length!=0).Distinct().Order(StringComparer.Ordinal).ToArray();
        return Task.FromResult(new PackPanel(source,root.Revision.ToString(),view.Stamp.CatalogRev,root.Watch,
            rules.Previous!=null,folders,rules.Rules.Select(r=>new PackRule(r.Action,r.Folder,r.Value)).ToArray(),
            rules.Rules.Where(r=>r.Folder!="" && !folders.Contains(r.Folder)).Select(r=>r.Folder).Distinct().ToArray()));
    }

    public Task<PackEffect> ChangePacksAsync(PackChange change,string? op,CancellationToken ct)
    {
        var view=scope.Current(ct);
        var root=scope.Root(change.SourceId,long.Parse(change.Revision));
        if (view.Stamp.CatalogRev!=change.CatalogRev) throw Error("RevisionConflict");
        var current=catalog.Settings(root.Id);
        var items=view.Assets.Where(a=>a.SourceId==root.Id).ToArray();
        if (change.Path!="" && !Modules.Library.Domain.FolderScope.Valid(change.Path)) throw Error("InvalidInput");
        if (change.Path!="" && !items.Any(a=>Within(change.Path,a.File.Key)) &&
            !current.Rules.Any(r=>r.Folder==change.Path)) throw Error("InvalidInput");
        if (change.Action=="merge" && !view.Packs.Any(p=>p.SourceId==root.Id && p.Path==change.Value))
            throw Error("InvalidInput");
        string? identity=change.Path=="" ? root.Identity : change.Action is "restore" or "resume" or "show" ?
            null : files.RootIdentity(Path.Combine(root.Path,change.Path));
        var target=change.Action=="merge"?files.RootIdentity(Path.Combine(root.Path,change.Value)):null;
        var next=PackPlanner.Adjust(current,root.Watch,new(change.Action,change.Path,change.Value,identity,target));
        var touched=items.Where(a=>Within(change.Path,a.File.Key)).Select(a=>a.Id).ToHashSet();
        var result=new PackEffect(view.Packs.Count(p=>p.SourceId==root.Id),
            PackPlanner.Group(items.Select(a=>a.File),next.Rules).Count,touched.Count,
            selection.Get().Scenes.Count(s=>s.Choices.Any(c=>c.Asset is {} r && touched.Contains(r.AssetId))),true);
        if (op!=null)
        {
            var watch=change.Action switch {"watch"=>true,"manual"=>false,"undo"=>current.WasWatched??root.Watch,_=>root.Watch};
            catalog.SaveSettings(root,next,watch,view.Stamp,op);
            changes.Watch(scope.Root(root.Id));
        }
        return Task.FromResult(result);
    }

    public Task<FolderChange> CheckChangesAsync(CancellationToken ct)
    {
        scope.Current(ct);
        AdvanceJobs?.Invoke();
        var active=roots.Roots();
        var (id,ticket)=changes.Next(active);
        var root=active.SingleOrDefault(r=>r.Id==id);
        return Task.FromResult(new FolderChange(id,root?.Revision.ToString(),ticket,ticket==null?null:"changed"));
    }

    public Task<ScanProgress> ScanChangesAsync(SourceItem source,string operation,string ticket,CancellationToken ct)
    {
        if (!changes.Take(source.SourceId,ticket)) throw Error("RevisionConflict");
        return scans.Start(source,operation,ct);
    }
}
