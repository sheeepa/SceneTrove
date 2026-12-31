using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class LibraryExchangeSearch
{
    internal Task<BasketView> BasketAsync(string[] requested,CancellationToken ct) =>
        WithEntries(requested,ct,(owner,stamp,entries,closed,grantKey,check)=>
            owner.View(stamp,entries,closed,grantKey,check));

    internal Task<BasketResultView> ApplyBasketAsync(string[] requested,BasketCommand command,string operation,CancellationToken ct)
    {
        if (command.Members is not {Length:>0 and <=512}) throw new ReadFailure("invalid_input");
        var submitted=command with {Members=command.Members.ToArray()};
        return WithEntries(requested,ct,(owner,stamp,entries,closed,grantKey,check)=>
            owner.Run(stamp,entries,closed,grantKey,submitted,operation,check));
    }

    Task<T> WithEntries<T>(string[] requested,CancellationToken ct,
        Func<ApplicationBasket,CatalogStamp,Dictionary<AssetReference,BasketEntry>,string[],string[],Action,T> run)
    {
        if (requested.Length>8 || requested.Distinct().Count()!=requested.Length)
            throw new ReadFailure("invalid_input");
        var ids=requested.Order(StringComparer.Ordinal).ToArray();
        return Task.Run(()=>
        {
            var basket=session.SharedBasket??throw new ReadFailure("not_available");
            var primary=session.Catalog.Browsable();
            var rows=new Dictionary<AssetReference,BasketEntry>();
            var disconnected=new List<string>();
            var pins=new List<ArchiveFiles.ClosedLibrary>();
            void Add(string library,string name,LinkedRoot[] roots,ManagedPack[] sourcesOfItems,StoredAsset[] items)
            {
                var owners=sourcesOfItems.ToDictionary(p=>p.Id,p=>p.Name);
                var available=roots.Where(r=>r.Linked).ToDictionary(r=>r.Id,r=>r.Online && sources.Current(r));
                foreach (var item in items)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!available.TryGetValue(item.SourceId,out bool online)) continue;
                    var key=item.Reference(library);
                    if(!rows.TryAdd(key,new(key,name,item.Name,item.Kind,item.HeightMm,!online,
                        owners.GetValueOrDefault(item.PackId)??"",Path.GetExtension(item.File.Key).TrimStart('.').ToUpperInvariant())))
                        throw new ReadFailure("stale_snapshot");
                }
            }
            void Verify()
            {
                ct.ThrowIfCancellationRequested();
                if(session.Catalog.Browsable().Stamp!=primary.Stamp) throw new ReadFailure("stale_snapshot");
                foreach (var pin in pins) pin.Check();
                if (ids.Any(id=>!grants.TryGetValue(id,out var g) || g.Until<=Environment.TickCount64))
                    throw new ReadFailure("not_available");
            }
            try
            {
                Add(session.LibraryId,Label(session.Home),primary.Roots,primary.Packs,primary.Assets);
                Access[] selected;
                lock(sync)
                {
                    Verify();
                    selected=ids.Select(id=>grants[id]).ToArray();
                }
                foreach(var grant in selected)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        var peer=new ArchiveFiles.ClosedLibrary(grant.Path);
                        var data=ReadPeer(peer,grant,ct);
                        pins.Add(peer);
                        Add(data.LibraryId,grant.Name,data.Roots,data.Packs,data.Assets);
                    }
                    catch (Exception e) when(e is DirectoryNotFoundException or FileNotFoundException ||
                        e is ReadFailure {Code:"library_busy"})
                    {
                        // A known, still approved library can be disconnected. Never expose its item names or counts.
                        disconnected.Add(grant.Name);
                    }
                }
                lock(sync)
                {
                    Verify();
                    return run(basket,primary.Stamp,rows,disconnected.ToArray(),ids,Verify);
                }
            }
            finally { foreach(var pin in pins) pin.Dispose(); }
        },ct);
    }

    static ReadOnlyInventory ReadPeer(ArchiveFiles.ClosedLibrary peer,Access grant,CancellationToken ct)
    {
        try
        {
            var data=SecondLibrary.Read(peer.FileName,grant.Id,grant.Packs,ct);
            Check(peer,data,grant);
            return data;
        }
        catch { peer.Dispose(); throw; }
    }
}
