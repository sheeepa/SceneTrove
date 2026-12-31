using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Application;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Application;
using SceneTrove.Modules.Library.Contracts;
using static SceneTrove.StudioHost.LibraryScope;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.StudioHost;

internal sealed class SourceService(LibraryScope scope,RootStore roots,CatalogStore catalog,LocalSources fs,
    SourcePolicy policy,RootChanges changes,ScanService scans,LibraryBackup backup) : ILibrary
{
    readonly Dictionary<string,(LinkedRoot Root, CatalogStamp Stamp,long Until)> offers=[];
    readonly Lock gate=new();

    public Task<RootCheck> CheckAsync(string path,CancellationToken ct) => Task.Run(()=>
    {
        ct.ThrowIfCancellationRequested();
        var stamp=scope.Stamp;
        var source=policy.Prepare(path,roots.Roots(),new DirectoryInfo(path).Name);
        var ticket=Guid.NewGuid().ToString("N");
        var top=new DirectoryInfo(source.Path).EnumerateFileSystemInfos()
            .Where(p=>p.LinkTarget==null && !p.Attributes.HasFlag(FileAttributes.ReparsePoint)).Take(1024).ToArray();
        lock(gate)
        {
            while (offers.Count>=16) offers.Remove(offers.First().Key);
            offers.Add(ticket,(source,stamp,Environment.TickCount64+180000));
        }
        return new RootCheck(ticket,source.Name,"folder",top.Count(d=>d is DirectoryInfo),0,
            top.Count(f=>Extension(f.Name) is "uproject" or "uplugin"),top.Count(f=>f is FileInfo && Known(f.Name)),
            "independent",stamp.CatalogRev);
    },ct);

    public Task CancelAsync(string ticket,CancellationToken ct)
    {
        lock(gate) offers.Remove(ticket);
        return Task.CompletedTask;
    }

    public Task<Linked> LinkAsync(string ticket,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock(gate)
        {
            if (!offers.Remove(ticket,out var offer) || offer.Until<=Environment.TickCount64 || !fs.Current(offer.Root))
                throw Error("RevisionConflict");
            policy.Validate(offer.Root.Path,roots.Roots());
            changes.Watch(offer.Root);
            var linked=roots.Link(offer.Root,offer.Stamp,ticket);
            return Task.FromResult(new Linked(linked.Id));
        }
    }

    public Task<ChangedSource> SetSourceAsync(SourceItem item,bool enabled,string operation,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock(gate)
        {
            var source=scope.Root(item.SourceId,long.Parse(item.Revision),false);
            if (enabled)
            {
                policy.Validate(source.Path,roots.Roots(),source.Id);
                if (fs.RootIdentity(source.Path)!=source.Identity) throw Error("NotVisible");
            }
            var result=roots.SetLink(item.SourceId,source.Revision,enabled,operation);
            changes.Watch(result);
            return Task.FromResult(new ChangedSource(true));
        }
    }

    public Task<SourceList> SourcesAsync(CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        var bySource=view.Assets.ToLookup(a=>a.SourceId);
        return Task.FromResult(new SourceList(view.Stamp.CatalogRev,roots.Roots().Select(source =>
        {
            if (!source.Linked) return new SourceItem(source.Id,"… "+source.Id[..Math.Min(8,source.Id.Length)],"disconnected","folder",
                source.Revision.ToString(),"disconnected","",0,0,0,0,0,0);
            var group=bySource[source.Id];
            return new SourceItem(source.Id,source.Name,source.Linked?source.Online?"active":"offline":"disconnected",
                "folder",source.Revision.ToString(),source.Phase,Path.GetDirectoryName(source.Path)??"",
                source.Seen,source.Files,group.Count(a=>a.State=="pending"),0,
                view.Packs.Count(p=>p.SourceId==source.Id),group.Count(a=>a.Entry));
        }).ToArray()));
    }

    public Task<SourceHealth> HealthAsync(string id,CancellationToken ct)
    {
        var view=scope.Current(ct);
        var items=view.Assets.Where(a=>a.SourceId==id).ToArray();
        var root=scope.Root(id);
        var counts=items.GroupBy(a=>a.State).ToDictionary(g=>g.Key,g=>g.Count());
        var groups=items.GroupBy(a=>a.Kind).Select(g=>new HealthGroup("",g.Key,g.Count(),
            g.Count(a=>a.Thumbnail!=null),g.Count(a=>a.Entry))).ToArray();
        return Task.FromResult(new SourceHealth(id,view.Stamp.ScopeEpoch,view.Stamp.CatalogRev,root.Seen,
            items.Length,counts.GetValueOrDefault("matched"),items.Count(a=>a.Thumbnail!=null),items.Count(a=>a.Entry),
            items.Count(a=>a.HeightMm==null),0,0,0,root.Seen-items.Length,0,0,counts.GetValueOrDefault("pending"),0,groups,counts));
    }

    public Task<PackageInfo> PackageAsync(string assetId,CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        var item=view.Assets.FirstOrDefault(a=>a.Id==assetId)??throw Error("NotVisible");
        var f=catalog.Facts(item)??throw Error("NotVisible");
        var ue=f.Unreal;
        var representation=ue==null ? new Representation(f.Format,f.Version,f.Unit,f.Basis,f.Width,f.Height,f.Depth,
            f.Alpha,f.Space,f.References.Select(r=>new ReferenceInfo(r.Role,r.Key,r.Available)).ToArray(),
            f.Parts.Select(p=>new FormatPart(p.Role,p.Label)).ToArray()) : null;
        scope.Verify(view.Stamp,ct);
        return Task.FromResult(new PackageInfo(item.Revision.ToString(),f.Status,ue==null?"exchange":"unverified",
            item.Kind,ue?.Raw??"",ue?.Registered??"",ue?.Exported??"",ue?.Engine??"",ue?.Ue4??0,ue?.Ue5??0,
            ue?.Names??0,ue?.Imports??0,ue?.Exports??0,ue?.Registrations??0,ue?.Hard??[],ue?.Soft??[],
            ue?.Components??0,ue?.Scripted??false,ue?.Tags??[],ue?.Meshes??[],f.XyzMm,f.Triangles,f.Slots,f.Lods,representation));
    }

    public Task<ScanProgress> StartScanAsync(SourceItem source,string operation,CancellationToken ct) => scans.Start(source,operation,ct);
    public Task<ScanProgress> PublishNextAsync(ScanProgress progress,bool pause,CancellationToken ct) =>
        scans.Advance(progress,pause,ct,publish:true);
    public Task<ScanProgress> AdvanceAsync(ScanProgress progress,bool pause,CancellationToken ct) => scans.Advance(progress,pause,ct);
    public Task<Parsed> ParseAsync(string id,string revision,CancellationToken ct) => scans.Parse(id,revision,ct);
    public Task<Enriched> EnrichAsync(string id,string revision,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        scope.Root(id,long.Parse(revision));
        // The trusted reader already returns the bounded PNG in the same observation as the metadata.
        return Task.FromResult(new Enriched(0,0));
    }
    public Task<LocalBackup> BackupAsync(string operation,CancellationToken ct)=>backup.CreateAsync(operation,ct);
}
