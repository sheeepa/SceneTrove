using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Adapters.Storage;
using SceneTrove.UseCases;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Metadata.Application;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.StudioHost;

// All product edits affect this library only. The physical pack keys continue to
// control visibility. No merge creates a new source grant or a file-copy approval.
internal sealed class PrimaryPacks(LibraryScope source,DocumentStore store,EditOwner? principal=null,
    string range="desktop",IReadScope? grant=null) : IClientProducts,ICommonMetadata
{
    const string Action="organize_pack";
    readonly string actor=principal?.Id??"desktop";
    sealed record Plan(string Key,CatalogStamp Stamp,PrimaryPreview Preview,ProductBook Next,long Until);
    readonly Dictionary<string,Plan> plans=new(StringComparer.Ordinal);
    readonly SemaphoreSlim serial=new(1,1);
    sealed record Current(Inventory View,ProductBook Book,Dictionary<AssetReference,StoredAsset> Rows,
        HashSet<string> Allowed,IReadOnlyDictionary<AssetReference,DocumentStore.Terms> Terms);
    static ReadFailure Unavailable()=>new("not_available");
    static ReadFailure Stale()=>new("stale_snapshot");
    static string Token()=>Guid.NewGuid().ToString("N");
    static string Digest<T>(T value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    static CommonFields? Fields(ProductProfile? p)=>p==null?null:
        new(p.Name,[..p.Tags],p.Description,p.Author,p.Vendor,p.Source,p.License,p.Evidence,p.Acquired,p.Notes);
    static ProductProfile? Profile(CommonFields? p)=>p==null?null:
        new("","",p.Product,p.Tags??throw new ReadFailure("invalid_input"),p.Description,p.Author,
            p.Vendor,p.Source,p.License,p.Evidence,p.Acquired,p.Notes);
    void Guard(CatalogStamp stamp,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        grant?.Check(stamp);
    }

    Current Snapshot(CancellationToken ct)
    {
        var view=source.Browsable(ct);
        Guard(view.Stamp,ct);
        var allowed=view.Packs.Where(p=>!p.Hidden && !p.Paused &&
            (grant==null || grant.Allowed.Contains(new(p.SourceId,p.Id,p.Generation.ToString()))))
            .Select(p=>p.Id).ToHashSet(StringComparer.Ordinal);
        return new(view,store.ReadProducts(view.Stamp),view.Assets.ToDictionary(a=>a.Reference(view.Stamp.LibraryId)),
            allowed,store.SearchTerms(view.Stamp,ct));
    }

    static StoredAsset Require(Current c,AssetReference key)
    {
        if(!c.Rows.TryGetValue(key,out var asset) || !c.Allowed.Contains(asset.PackId))throw Unavailable();
        return asset;
    }

    static ProductMember Member(Current c,PrimaryMembership lookup,StoredAsset asset)
    {
        var key=asset.Reference(c.View.Stamp.LibraryId);
        var personal=c.Terms.GetValueOrDefault(key);
        var values=lookup.Resolve(asset,personal?.Tags??[],personal?.Description,personal?.ManualDescription==true);
        return new(key,asset.Name,values.Profile?.Name,values.Tags,values.Description,
            values.Choice?.Exclusions.ToArray()??[],values.Choice?.NoDescription==true,values.Choice?.Fixed==true);
    }

    bool CanUndo(ProductBook book,AssetReference item)=>book.Undo!=null && book.Actor==actor &&
        book.Scope==range && book.Anchor==item;

    public void CheckTerms(CatalogStamp stamp,MetadataBook candidate,CancellationToken ct)
    {
        var current=store.ReadVocabulary(stamp);
        if(current.Version==0)return;
        var vocabulary=new VocabularyIndex(current.Current);
        foreach(var row in candidate.Rows)
        {
            ct.ThrowIfCancellationRequested();
            foreach(var tag in row.Tags)vocabulary.CheckPath(false,tag);
            foreach(var link in row.Aliases)vocabulary.CheckPersonal(link);
        }
    }

    public Func<MetadataEntry,MetadataEntry> Projection(CatalogStamp stamp,CancellationToken ct)
    {
        var c=Snapshot(ct);
        if(stamp!=c.View.Stamp)throw Stale();
        var vocabulary=new VocabularyIndex(VocabularyIndex.Active(store.ReadVocabulary(stamp)));
        var index=new PrimaryMembership(c.Book.Current,c.View,c.Allowed);
        return row=>
        {
            if(!c.Rows.TryGetValue(row.Asset,out var asset) || !c.Allowed.Contains(asset.PackId))return row;
            var effective=index.Resolve(asset,row.Tags,row.Description,row.Manual.Contains("description"));
            return vocabulary.Effective(row with {Tags=effective.Tags,Description=effective.Description});
        };
    }

    public Task<ProductOption[]> ListAsync(CancellationToken ct)=>Task.Run(()=>
    {
        var c=Snapshot(ct);
        var index=new PrimaryMembership(c.Book.Current,c.View,c.Allowed);
        var visible=c.View.Assets.Where(a=>a.Entry && c.Allowed.Contains(a.PackId))
            .GroupBy(index.Id).Where(g=>g.Key!=null && index.Visible(g.Key));
        var result=visible.Select(g=>
        {
            ct.ThrowIfCancellationRequested();
            var item=g.First();
            return new ProductOption(item.Reference(c.View.Stamp.LibraryId),index.Resolve(item,[],null,false).Profile!.Name,g.Count());
        }).OrderBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ThenBy(p=>p.Representative.AssetId,StringComparer.Ordinal).ToArray();
        Guard(c.View.Stamp,ct);
        source.Verify(c.View.Stamp,ct);
        return result;
    },ct);

    public Task<PrimaryView> ReadAsync(AssetReference item,CancellationToken ct)=>Task.Run(()=>
    {
        var c=Snapshot(ct);
        var asset=Require(c,item);
        var index=new PrimaryMembership(c.Book.Current,c.View,c.Allowed);
        var group=index.Id(asset);
        if(!index.Visible(group))throw Unavailable();
        var linked=group==null?[]:c.Rows.Where(p=>c.Allowed.Contains(p.Value.PackId) &&
            index.Id(p.Value)==group).Select(p=>p.Key).ToArray();
        var values=index.Resolve(asset,[],null,false);
        Guard(c.View.Stamp,ct);
        source.Verify(c.View.Stamp,ct);
        return new PrimaryView(c.Book.Version,Member(c,index,asset),Fields(values.Profile),linked,CanUndo(c.Book,item));
    },ct);

    public Task<PrimaryPreview> PreviewAsync(PrimaryEdit edit,CancellationToken ct)=>PreviewAsync(edit,Token(),ct);

    public Task<PrimaryPreview> PreviewAsync(PrimaryEdit edit,string request,CancellationToken ct)
    {
        if(edit.Items is not {Length:>=1 and <=128} || edit.Items.Distinct().Count()!=edit.Items.Length ||
            !Guid.TryParseExact(request,"N",out _))throw new ReadFailure("invalid_input");
        var frozen=edit with {Items=[..edit.Items],Fields=Fields(Profile(edit.Fields))};
        return Task.Run(async()=>
        {
            await serial.WaitAsync(ct);
            try
            {
                var c=Snapshot(ct);
                var rows=frozen.Items.Select(k=>Require(c,k)).ToArray();
                var peer=frozen.Target is {} target?Require(c,target):null;
                var key=Digest(frozen);
                foreach(var stale in plans.Where(kv=>kv.Value.Until<Environment.TickCount64).ToArray())plans.Remove(stale.Key);
                if(plans.TryGetValue(request,out var existing))
                {
                    if(existing.Key!=key)throw new ReadFailure("operation_mismatch");
                    if(existing.Stamp!=c.View.Stamp)throw Stale();
                    return existing.Preview;
                }
                if(principal!=null && store.FindEdit(c.View.Stamp,actor,range,Action,request)!=null)
                    throw new ReadFailure("operation_mismatch");
                var old=c.Book;
                var undo=frozen.Change=="undo";
                if(undo && (frozen.Items.Length!=1 || !CanUndo(old,frozen.Items[0]) ||
                    frozen.Target!=null || frozen.Tag!=null || frozen.Fields!=null))throw Unavailable();
                var next=undo?old.Undo!:PrimaryMembership.Change(old.Current,c.View,frozen.Change,rows,
                    Profile(frozen.Fields),peer,frozen.Tag);
                if(Digest(old.Current)==Digest(next))throw new ReadFailure("no_changes");
                var vocabulary=new VocabularyIndex(VocabularyIndex.Active(store.ReadVocabulary(c.View.Stamp)));
                foreach(var tag in next.Products.SelectMany(p=>p.Tags))vocabulary.CheckPath(false,tag);
                var prior=new PrimaryMembership(old.Current,c.View,c.Allowed);
                var updated=new PrimaryMembership(next,c.View,c.Allowed);
                var differences=new List<PrimaryDiff>();
                int count=0;
                var affected=new List<AssetReference>();
                var focus=frozen.Items.ToHashSet();
                if(frozen.Target is {} aim)focus.Add(aim);
                foreach(var (reference,row) in c.Rows)
                {
                    ct.ThrowIfCancellationRequested();
                    var a=prior.Id(row);
                    var b=updated.Id(row);
                    if(a==b && !focus.Contains(reference) && !prior.ExceptionChanged(updated,reference) &&
                        !prior.ProfileChanged(updated,a))continue;
                    if(!prior.Visible(a) || !updated.Visible(b) || !c.Allowed.Contains(row.PackId))throw Unavailable();
                    var before=Member(c,prior,row);
                    var after=Member(c,updated,row);
                    if(a==b && !prior.ProfileChanged(updated,a) && Digest(before)==Digest(after))continue;
                    count++;
                    affected.Add(reference);
                    if(differences.Count<128)differences.Add(new(before,after));
                }
                if(count==0)throw new ReadFailure("no_changes");
                var identity=Digest(affected.OrderBy(r=>r.AssetId,StringComparer.Ordinal).ToArray());
                if(undo && old.Affected!=identity)throw Stale();
                var ticket=Token();
                var entry=new ProductBook(checked(old.Version+1),c.View.Stamp.LibraryId,next,undo?null:old.Current,
                    actor,range,ticket,frozen.Items[0],identity);
                if(JsonSerializer.SerializeToUtf8Bytes(entry).Length>4<<20)throw new ReadFailure("limit_exceeded");
                var preview=new PrimaryPreview(ticket,frozen.Change,differences.ToArray(),count,old.Version,
                    Fields(prior.Resolve(rows[0],[],null,false).Profile),Fields(updated.Resolve(rows[0],[],null,false).Profile));
                Guard(c.View.Stamp,ct);
                source.Verify(c.View.Stamp,ct);
                while(plans.Count>=4)plans.Remove(plans.MinBy(p=>p.Value.Until).Key);
                plans.Add(request,new(key,c.View.Stamp,preview,entry,Environment.TickCount64+300000));
                return preview;
            }
            finally {serial.Release();}
        },ct);
    }

    public Task<PrimaryResult> ApplyAsync(string ticket,CancellationToken ct)=>CommitAsync(ticket,null,null,null,ct);

    public Task<PrimaryResult> CommitAsync(string? ticket,string? request,PrimaryEdit? edit,AssetReference? status,
        CancellationToken ct)=>Task.Run(async()=>
    {
        await serial.WaitAsync(ct);
        try
        {
            var c=Snapshot(ct);
            if(principal!=null)
            {
                if(request==null || !Guid.TryParseExact(request,"N",out _))throw Unavailable();
                var key=status??edit?.Items.FirstOrDefault()??throw Unavailable();
                Require(c,key);
                if(store.FindEdit(c.View.Stamp,actor,range,Action,request) is {} receipt)
                {
                    if(receipt.Target!=key)throw Unavailable();
                    if(edit!=null && (receipt.Digest!=Digest(edit) || receipt.Operation!=ticket))
                        throw new ReadFailure("operation_mismatch");
                    Guard(c.View.Stamp,ct);
                    return new PrimaryResult(receipt.Undo?"undone":"applied",receipt.Operation,receipt.Version);
                }
                if(status!=null)throw Unavailable();
            }
            if(ticket==null)throw Stale();
            if(principal==null && c.Book.Actor==actor && c.Book.LastOperation==ticket)
                return new PrimaryResult(c.Book.Undo==null?"undone":"applied",ticket,c.Book.Version);
            var pair=plans.SingleOrDefault(p=>p.Value.Preview.Ticket==ticket);
            if(pair.Value is not {} plan || plan.Stamp!=c.View.Stamp || plan.Preview.Version!=c.Book.Version ||
                plan.Until<Environment.TickCount64)throw Stale();
            if(principal!=null && (request!=pair.Key || edit==null || plan.Key!=Digest(edit)))
                throw new ReadFailure("operation_mismatch");
            foreach(var change in plan.Preview.Differences)Require(c,change.Before.Asset);
            var undo=plan.Preview.Change=="undo";
            ApprovedEdit? approved=principal==null?null:new(new(principal,range,Action,request!,plan.Key,
                plan.Next.Anchor!.Value,ticket,plan.Next.Version,undo),now=>Guard(now,ct));
            Guard(plan.Stamp,ct);
            store.SaveProducts(plan.Stamp,plan.Next,approved,ct);
            plans.Remove(pair.Key);
            return new PrimaryResult(undo?"undone":"applied",ticket,plan.Next.Version);
        }
        finally {serial.Release();}
    },ct);
}
