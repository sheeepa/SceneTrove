using System.Text;
using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.Adapters.Storage;

// The singleton contains version, undo and replay data. The rows retain the revision
// in their primary key. A new file at the same location cannot inherit an old edit.
internal static class MetadataRows
{
    const int Max=4<<20;
    sealed record Header(MetadataBook State,int Count,string Digest);
    static ReadFailure Invalid()=>new("invalid_metadata");

    internal static void Create(Tx tx)
    {
        tx.Exec("""
            CREATE TABLE metadata_rows(asset TEXT NOT NULL,rev TEXT NOT NULL,body TEXT NOT NULL,
                edited INTEGER NOT NULL CHECK(edited>0),
                PRIMARY KEY(asset,rev)) WITHOUT ROWID;
            PRAGMA user_version=2;
            """);
    }

    static IEnumerable<MetadataEntry> Ordered(MetadataBook book)=>book.Rows
        .OrderBy(r=>r.Asset.AssetId,StringComparer.Ordinal).ThenBy(r=>r.Asset.Revision,StringComparer.Ordinal);
    static string Fingerprint(MetadataBook book)=>Tx.Digest(Ordered(book).ToArray());

    static int CheckSize(Tx tx)
    {
        var (count,total)=tx.All("SELECT count(*),coalesce(sum(length(CAST(body AS BLOB))),0) FROM metadata_rows",
            r=>(r.GetInt64(0),r.GetInt64(1))).Single();
        if(total>Max || count>65536)throw new ReadFailure("over_budget");
        return (int)count;
    }

    internal static MetadataBook Read(Tx tx,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (version,data)=DocumentStore.Read(tx,"metadata");
        var library=tx.Stamp().LibraryId;
        if(tx.Number("PRAGMA user_version")==1)
        {
            var legacy=data==null?MetadataBook.Empty:Tx.Decode<MetadataBook>(data);
            if(legacy.Version!=version || version!=0 && legacy.LibraryId!=library)throw Invalid();
            return legacy;
        }
        int count=CheckSize(tx);
        if(data==null)return count==0 && version==0?MetadataBook.Empty:throw Invalid();
        var header=Tx.Decode<Header>(data);
        if(header.Count!=count || header.State.Version!=version || header.State.LibraryId!=library ||
            header.State.Rows.Length!=0)throw Invalid();
        var rows=tx.All("SELECT asset,rev,body FROM metadata_rows ORDER BY asset,rev",r=>
        {
            ct.ThrowIfCancellationRequested();
            var entry=Tx.Decode<MetadataEntry>(r.GetString(2));
            if(entry.Asset!=new AssetReference(library,r.GetString(0),r.GetString(1)))throw Invalid();
            return entry;
        });
        var result=header.State with {Rows=rows};
        if(Fingerprint(result)!=header.Digest || Encoding.UTF8.GetByteCount(Tx.Encode(result))>Max)throw Invalid();
        return result;
    }

    static string SearchKey(MetadataEntry? row)=>row==null ||
        row.Title==null && row.Tags.Length==0 && row.Aliases.Length==0 && row.Category==null && row.Description==null && !row.Manual.Contains("description")
        ? "":Tx.Digest(new {row.Title,row.Tags,row.Aliases,row.Category,row.Description,row.Manual});

    internal sealed record Delta(AssetReference Key,string? Body);
    internal sealed record Batch(long Version,string? Before,string After,Delta[] Changes,bool Refresh);
    static string EncodeHeader(MetadataBook book)=>Tx.Encode(new Header(book with {Rows=[]},book.Rows.Length,Fingerprint(book)));

    // Capture at most one approved batch of earlier values. The full candidate has already
    // passed domain validation. Reconstruct its predecessor to detect any unrelated change.
    internal static Batch? Prepare(LibraryDatabase database,CatalogStamp stamp,long previous,string body,CancellationToken ct)
    {
        var book=Tx.Decode<MetadataBook>(body);
        if(book.LibraryId!=stamp.LibraryId || book.Rows.Length>65536 || book.Undo.Length>128 ||
            book.Version!=checked(previous+1))throw Invalid();
        var rows=book.Rows.ToDictionary(row=>row.Asset);
        var prior=database.Read(tx=>
        {
            ct.ThrowIfCancellationRequested();
            tx.Require(stamp);
            var (version,stored)=DocumentStore.Read(tx,"metadata");
            if(version!=previous)return null;
            var header=stored==null?null:Tx.Decode<Header>(stored);
            var undo=book.Undo.Length!=0?book.Undo:header?.State.Undo??[];
            if(undo.Length is <1 or >128 || undo.DistinctBy(r=>r.Asset).Count()!=undo.Length)throw Invalid();
            var original=new Dictionary<AssetReference,string?>();
            foreach(var row in undo)
            {
                ct.ThrowIfCancellationRequested();
                var key=row.Asset;
                if(key.LibraryId!=stamp.LibraryId)throw Invalid();
                original.Add(key,tx.Text("SELECT body FROM metadata_rows WHERE asset=$p0 AND rev=$p1",key.AssetId,key.Revision));
            }
            return new {header,stored,original};
        });
        if(prior==null)return null;
        var delta=new List<Delta>();
        bool refresh=false;
        foreach(var (key,value) in prior.original)
        {
            ct.ThrowIfCancellationRequested();
            var old=value==null?null:Tx.Decode<MetadataEntry>(value);
            var next=rows.GetValueOrDefault(key);
            var encoded=next==null?null:Tx.Encode(next);
            if(value!=encoded)
            {
                delta.Add(new(key,encoded));
                refresh|=SearchKey(old)!=SearchKey(next);
            }
            if(old==null)rows.Remove(key);
            else rows[key]=old;
        }
        if(prior.header==null ? rows.Count!=0 : rows.Count!=prior.header.Count ||
            Fingerprint(book with {Rows=rows.Values.ToArray()})!=prior.header.Digest)
            throw new ReadFailure("stale_snapshot");
        return new(book.Version,prior.stored,EncodeHeader(book),delta.ToArray(),refresh);
    }

    static void Upsert(Tx tx,AssetReference key,string encoded,long version)
    {
        if(tx.Exec("""
            INSERT INTO metadata_rows VALUES($p0,$p1,$p2,$p3)
            ON CONFLICT(asset,rev) DO UPDATE SET body=excluded.body,edited=excluded.edited
            """,key.AssetId,key.Revision,encoded,version)!=1)throw Invalid();
    }

    internal static bool Write(Tx tx,Batch? batch,long previous,CancellationToken ct)
    {
        if(batch==null || DocumentStore.Read(tx,"metadata")!=(previous,batch.Before))throw new ReadFailure("stale_snapshot");
        foreach(var change in batch.Changes)
        {
            ct.ThrowIfCancellationRequested();
            if(change.Body!=null)Upsert(tx,change.Key,change.Body,batch.Version);
            else if(tx.Exec("DELETE FROM metadata_rows WHERE asset=$p0 AND rev=$p1",
                change.Key.AssetId,change.Key.Revision)!=1)throw Invalid();
        }
        DocumentStore.Save(tx,"metadata",previous,batch.Version,batch.After);
        return batch.Refresh;
    }

    internal static void Upgrade(Tx tx,MetadataBook book,CancellationToken ct)
    {
        foreach(var row in book.Rows)
        {
            ct.ThrowIfCancellationRequested();
            Upsert(tx,row.Asset,Tx.Encode(row),book.Version);
        }
        if(tx.Exec("UPDATE metadata SET body=$p0 WHERE singleton=1 AND rev=$p1",EncodeHeader(book),book.Version)!=1)
            throw Invalid();
    }
}
