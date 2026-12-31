using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Adapters.Storage;

public sealed partial class CatalogStore(LibraryDatabase database) : IManagedCatalog
{
    readonly ScanJournal journal = new(database);
    readonly Inventory?[] views=new Inventory?[2];
    public bool CanContinue(CatalogStamp original,CatalogStamp current) => database.CanContinue(original,current);
    public Inventory Snapshot()=>Read(false);
    public Inventory Browsable()=>Read(true);
    Inventory Read(bool offline)=>database.Read(tx =>
    {
        int include=offline?1:0;
        var cached=views[include];
        var stamp = tx.Stamp();
        var roots = tx.All("SELECT * FROM roots WHERE linked=1 AND (online=1 OR $p0=1) ORDER BY label,id", RootStore.Map,include);
        // Scan checkpoints do not change the catalog generation, but they change the ability
        // to act on a source. Never serve a cached phase to Workshop or a delivery plan.
        if (cached?.Stamp == stamp)
        {
            if (!cached.Roots.SequenceEqual(roots)) cached=cached with {Roots=roots};
            return views[include]=cached;
        }
        var packs = tx.All("""
            SELECT p.body FROM packs p JOIN roots r ON p.source=r.id
            WHERE r.linked=1 AND (r.online=1 OR $p0=1) AND p.live=1
            """,r => Tx.Decode<ManagedPack>(r.GetString(0)),include);
        var items = tx.All("""
            SELECT f.body FROM files f JOIN roots r ON r.id=f.source
            WHERE r.linked=1 AND (r.online=1 OR $p0=1) AND f.live=1
            """, r => Tx.Decode<StoredAsset>(r.GetString(0)),include);
        return views[include]=new(stamp,roots,packs,items);
    });

    public StoredAsset[] Previous(string sourceId, bool includeMissing = false) => database.Read(tx =>
        tx.All("SELECT body FROM files WHERE source=$p0 AND (live=1 OR $p1=1) ORDER BY live DESC,id",
            r => Tx.Decode<StoredAsset>(r.GetString(0)),sourceId,includeMissing));
    public ManagedPack[] PreviousPacks(string sourceId) => database.Read(tx =>
        tx.All("SELECT body FROM packs WHERE source=$p0 ORDER BY live DESC,id",
            r => Tx.Decode<ManagedPack>(r.GetString(0)), sourceId));

    public StoredAsset[] History(string assetId) => database.Read(tx =>
        tx.All("SELECT body FROM versions WHERE asset=$p0 ORDER BY rev DESC LIMIT 128",
            r => Tx.Decode<StoredAsset>(r.GetString(0)),assetId));

    public FormatObservation? Facts(StoredAsset asset) => database.Read(tx =>
        tx.Text("SELECT body FROM facts WHERE asset=$p0 AND rev=$p1",asset.Id,asset.Revision) is {} text ?
            Tx.Decode<FormatObservation>(text, 8*1024*1024) : null);

    public byte[] Thumbnail(string id) => database.Read(tx =>
        tx.Scalar("SELECT png FROM previews WHERE hash=$p0 AND length(png)<=8388608",id) as byte[] ?? []);

    public PackSettings Settings(string sourceId) => database.Read(tx => Settings(tx,sourceId));
    static PackSettings Settings(Tx tx,string sourceId) =>
        tx.Text("SELECT body FROM rules WHERE source=$p0",sourceId) is {} body
            ? Tx.Decode<PackSettings>(body) : new(0,[],null,null);

    public void SaveSettings(LinkedRoot root,PackSettings next,bool watch,CatalogStamp expected,string operation) =>
        database.Write(tx =>
        {
            var digest = Tx.Digest(new {root.Id,next,watch});
            if (tx.Receipt(operation,"settings",digest)!=null) return 0;
            tx.Require(expected);
            var current=RootStore.Require(tx,root.Id);
            if (current.Revision!=root.Revision || !current.Linked || !current.Online || current.Phase=="scanning" ||
                Settings(tx,root.Id).Version+1!=next.Version) throw new ReadFailure("stale_snapshot");
            tx.Exec("INSERT OR REPLACE INTO rules VALUES($p0,$p1)",root.Id,Tx.Encode(next));
            tx.Exec("UPDATE roots SET watch=$p0,rev=rev+1,phase='ready' WHERE id=$p1",watch,root.Id);
            // New scope is immediately authoritative. Keep old records private until reconciliation.
            tx.Exec("UPDATE files SET live=0 WHERE source=$p0",root.Id);
            tx.Exec("UPDATE packs SET live=0 WHERE source=$p0",root.Id);
            tx.Emit("scope",root.Id,scope:true);
            tx.Record(operation,"settings",digest,"ok");
            return 0;
        });

    public void PinCover(ManagedPack pack,StoredAsset? asset,CatalogStamp expected,string operation) =>
        database.Write(tx =>
        {
            var digest=Tx.Digest(new {pack.Id,pack.Generation,Asset=asset?.Id,Revision=asset?.Revision});
            if (tx.Receipt(operation,"cover",digest)!=null) return 0;
            tx.Require(expected);
            if (asset!=null)
            {
                tx.Visible(asset.Reference(expected.LibraryId));
                if (asset.PackId!=pack.Id || asset.Thumbnail==null) throw new ReadFailure("no_preview");
            }
            var changed = pack with { Pinned=asset?.Id };
            if (tx.Exec("UPDATE packs SET body=$p0 WHERE id=$p1 AND body=$p2 AND live=1",
                Tx.Encode(changed),pack.Id,Tx.Encode(pack))!=1) throw new ReadFailure("stale_snapshot");
            tx.Emit("catalog",pack.Id,catalog:true);
            tx.Record(operation,"cover",digest,"ok");
            return 0;
        });

    // Completion joins all model batches in this source. A dependency in a different
    // batch still belongs in the actual folder view, never as an extra gallery object.
    public void ClassifyImages(CatalogStamp expected,string sourceId) => database.Write(tx=>
    {
        tx.Require(expected);
        var used=tx.All("""
            SELECT DISTINCT json_extract(e.value,'$.Key')
            FROM files f JOIN facts x ON x.asset=f.id AND x.rev=f.rev, json_each(x.body,'$.References') e
            WHERE f.source=$p0 AND f.live=1 AND json_extract(e.value,'$.Available')=1
            """,r=>r.GetString(0),sourceId).ToHashSet(StringComparer.Ordinal);
        var images=tx.All("""
            SELECT body FROM files WHERE source=$p0 AND live=1 AND json_extract(body,'$.Kind') IN ('image','mapImage')
            """,r=>Tx.Decode<StoredAsset>(r.GetString(0)),sourceId);
        int changed=0;
        foreach (var item in images)
        {
            bool companion=used.Contains(item.File.Key);
            var next=item with {Kind=companion?"mapImage":"image",Entry=!companion};
            if (item!=next)
                changed+=tx.Exec("UPDATE files SET body=$p0 WHERE id=$p1 AND rev=$p2",Tx.Encode(next),item.Id,item.Revision);
        }
        if(changed>0) tx.Emit("catalog",sourceId,catalog:true);
        return 0;
    });

    static void RecordProofs(Tx tx,CatalogStamp expected,VerifiedContent[] verified)
    {
        foreach (var (item,hash) in verified)
        {
            if (item.File.Sha256.Length!=0 || hash.Length!=64 || !hash.All(char.IsAsciiHexDigit))
                throw new ReadFailure("invalid_input");
            tx.Visible(item.Reference(expected.LibraryId));
            var next=item with {File=item.File with {Sha256=hash}};
            if (tx.Exec("UPDATE files SET body=$p0 WHERE id=$p1 AND body=$p2 AND live=1",
                Tx.Encode(next),item.Id,Tx.Encode(item))!=1) throw new ReadFailure("stale_snapshot");
        }
    }

    public CatalogStamp ConfirmContent(CatalogStamp expected,VerifiedContent[] verified) => database.Write(tx =>
    {
        tx.Require(expected);
        if (verified.Length is 0 or >2048) throw new ReadFailure("invalid_batch");
        RecordProofs(tx,expected,verified);
        tx.Emit("catalog",verified[0].Before.SourceId,catalog:true);
        return tx.Stamp();
    });

    public void PublishFacts(CatalogStamp expected,InspectionResult[] batch,VerifiedContent[] verified) => database.Write(tx =>
    {
        tx.Require(expected);
        RecordProofs(tx,expected,verified);
        if (batch.Length is 0 or > 32) throw new ReadFailure("invalid_batch");
        foreach(var item in batch)
        {
            var asset=item.Asset;
            var facts=item.Facts;
            tx.Visible(asset.Reference(expected.LibraryId));
            if (facts.PreviewPng is { Length: > 0 and <= 8388608 } png)
            {
                string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png));
                tx.Exec("INSERT OR IGNORE INTO previews VALUES($p0,$p1)",hash,png);
                if (asset.Kind!="model" || !ModelCovers.Retain(tx,asset.Reference(expected.LibraryId),asset.Thumbnail))
                    asset=asset with {Thumbnail=hash};
            }
            var encoded=Tx.Encode(facts with {PreviewPng=null});
            if (System.Text.Encoding.UTF8.GetByteCount(encoded)>8*1024*1024) throw new ReadFailure("over_budget");
            tx.Exec("INSERT OR REPLACE INTO facts VALUES($p0,$p1,$p2)",asset.Id,asset.Revision,encoded);
            tx.Exec("UPDATE files SET body=$p0 WHERE id=$p1 AND rev=$p2",Tx.Encode(asset),asset.Id,asset.Revision);
        }
        tx.Emit("catalog",batch[0].Asset.SourceId,catalog:true);
        return 0;
    });

    public ScanLease Begin(LinkedRoot root,string operation) => journal.Begin(root,operation);
    public ScanLease Checkpoint(ScanLease expected,SourceFile[] additions,int blocked,string state,Publication? visible=null) =>
        journal.Checkpoint(expected,additions,blocked,state,visible);
    public SourceFile[] Staged(ScanLease current) => journal.Staged(current);
    public ScanLease Publish(ScanLease expected,Publication result) => journal.Publish(expected,result);
}
