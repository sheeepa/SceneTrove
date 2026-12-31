using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Delivery.Contracts;
using SceneTrove.Modules.Relations.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.StudioHost;

internal sealed record ProjectScope(CatalogStamp Stamp,DeliverySource[] Inputs,PackKey[] Packs,
    AssetReference[] Selected,long Links,string? CheckId,string? CheckVersion);

internal sealed class ProjectInputs(ManagedSession owner,LibraryScope scope,IRelationSource relations)
{
    public async Task VerifyOriginalAsync(TrialItem row,CatalogStamp stamp,CancellationToken ct)
    {
        var now=scope.Current(ct);
        if(now.Stamp!=stamp || row.Source.LibraryId!=owner.LibraryId)throw new ReadFailure("stale_snapshot");
        var asset=now.Assets.SingleOrDefault(a=>a.Reference(owner.LibraryId)==row.Source)??throw new ReadFailure("not_available");
        var root=now.Roots.Single(r=>r.Id==asset.SourceId);
        if(owner.Documents.For(row.Source)?.Usage!="yes" || ArchivePreflight.Permission(owner,row.Source)!=row.Permission)
            throw new ReadFailure("copy_not_approved");
        var seen=await new LocalSources().ObserveAsync(root,asset.File.Key,null,ct);
        if(seen!=asset.File || seen.Sha256!=row.Digest)throw new ReadFailure("source_changed");
        scope.Verify(stamp,ct);
    }

    public async Task<ProjectScope> ReadAsync(AssetReference[] selected,bool wholePack,CancellationToken ct,bool nativeReceiver=false)
    {
        if(selected is not {Length:>0 and <=128} || selected.Distinct().Count()!=selected.Length)
            throw new ReadFailure("invalid_input");
        var view=scope.Current(ct);
        var visible=view.Packs.Where(p=>!p.Hidden && !p.Paused).ToDictionary(p=>p.Id);
        var items=view.Assets.Where(a=>visible.ContainsKey(a.PackId)).ToDictionary(a=>a.Reference(owner.LibraryId));
        var packIds=new HashSet<string>();
        foreach(var pick in selected)
        {
            if(!items.TryGetValue(pick,out var item) || !item.Entry)throw new ReadFailure("not_available");
            packIds.Add(item.PackId);
        }
        // An explicit whole-pack request expands source groups once, never while confirming a later request.
        var frozen=wholePack?items.Where(p=>p.Value.Entry && packIds.Contains(p.Value.PackId))
            .Select(p=>p.Key).OrderBy(k=>k.AssetId,StringComparer.Ordinal).ToArray():selected;
        if(frozen.Length>128)throw new ReadFailure("limit_exceeded");
        var hard=new Dictionary<AssetReference,HashSet<string>>();
        var specIssues=new HashSet<AssetReference>();
        var missing=new HashSet<AssetReference>();
        var members=new Dictionary<AssetReference,ArchiveFile>();
        foreach(var entry in frozen)
        {
            ct.ThrowIfCancellationRequested();
            var problems=new HashSet<string>();
            var sources=new Dictionary<string,ArchiveSource>();
            var (document,updated)=await ArchivePreflight.CollectAsync(owner,view,[entry],sources,problems,ct,nativeReceiver);
            view=updated;
            hard[entry]=problems;
            foreach(var file in document.Files)
            {
                if(!items.TryGetValue(file.Asset,out var asset) || !visible.ContainsKey(asset.PackId))
                    throw new ReadFailure("not_available");
                if(members.TryGetValue(file.Asset,out var earlier) &&
                   (earlier.Sha256!=file.Sha256 || earlier.Rights!=file.Rights ||
                    !earlier.Needs.SequenceEqual(file.Needs)))throw new ReadFailure("source_changed");
                members[file.Asset]=file;
            }
            if(members.Count>2048)throw new ReadFailure("limit_exceeded");
        }
        var preset=(await owner.Quality.ValidatorsAsync(ct)).Items.SingleOrDefault(x=>x.Default);
        if(preset!=null)
        {
            var quality=await owner.Quality.ReviewAsync(preset.Id,preset.Generation,frozen,ct);
            foreach(var row in quality.Items)
            {
                if(row.Results.Any(v=>v.Status is "high" or "low"))specIssues.Add(row.Asset);
                if(row.Results.Any(v=>v.Status=="unknown"))missing.Add(row.Asset);
            }
        }
        var projection=await relations.ReadAsync(view.Stamp,ct);
        var known=projection.Items.Where(r=>r.Current).ToDictionary(r=>r.Asset);
        var refreshed=view.Assets.ToDictionary(x=>x.Reference(owner.LibraryId));
        var packs=new HashSet<PackKey>();
        var rows=new List<DeliverySource>();
        foreach(var (asset,file) in members.OrderBy(p=>p.Value.Name,StringComparer.Ordinal))
        {
            ct.ThrowIfCancellationRequested();
            if(!refreshed.TryGetValue(asset,out var item) || !known.TryGetValue(asset,out var facts))
                throw new ReadFailure("not_available");
            var pack=visible[item.PackId];
            packs.Add(new(pack.SourceId,pack.Id,pack.Generation.ToString()));
            var observation=owner.Catalog.Facts(item);
            var ext=Extension(item.File.Key);
            bool side=ext is "uexp" or "ubulk" or "uptnl";
            string? package=facts.PackageKey;
            string? engine=observation?.Unreal?.Engine;
            var issues=hard.GetValueOrDefault(asset)??[];
            var warnings=new HashSet<string>();
            if(specIssues.Contains(asset))warnings.Add("over_spec");
            if(missing.Contains(asset))warnings.Add("unknown_spec");
            if(side)
            {
                var parents=members.Values.Where(x=>x.Needs.Contains(file.Name) &&
                    Extension(x.Name) is "uasset" or "umap").Take(2).ToArray();
                if(parents.Length!=1)issues.Add("unknown_mount");
                else
                {
                    var main=parents[0].Asset;
                    package=known.GetValueOrDefault(main)?.PackageKey;
                    engine=owner.Catalog.Facts(refreshed[main])?.Unreal?.Engine;
                }
            }
            if(facts.Truncated || projection.Truncated)issues.Add("incomplete_dependencies");
            if(observation?.Unreal is {} ue)
            {
                warnings.Add("dynamic_unknown");
                if(ue.Scripted)warnings.Add("scripted_asset");
            }
            if(observation?.Kind=="model" && observation.Slots==null)warnings.Add("unknown_slots");
            if(item.Entry && observation?.XyzMm.Any(d=>d==null)!=false)warnings.Add("unknown_dimensions");
            var terms=owner.Documents.For(asset);
            string permission=ArchivePreflight.Permission(owner,asset)??"";
            if(terms?.Usage!="yes" || !facts.CanCopy)issues.Add("copy_not_approved");
            if(permission!=file.Rights || file.Sha256!=item.File.Sha256)throw new ReadFailure("source_changed");
            var purpose=side?"sidecar":frozen.Contains(asset)?"object":"dependency";
            rows.Add(new(asset,item.Name,file.Name,ext,purpose,file.Sha256,file.Bytes,permission,package,engine,
                file.Needs,issues.Order().ToArray(),warnings.Order().ToArray(),checked((int?)observation?.Slots),observation?.XyzMm??[]));
        }
        scope.Verify(view.Stamp,ct);
        return new(view.Stamp,rows.ToArray(),packs.OrderBy(p=>p.PackId,StringComparer.Ordinal).ToArray(),
            frozen,projection.Version,preset?.Id,preset?.Generation);
    }
}
