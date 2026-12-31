using SceneTrove.Kernel;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.Adapters.Storage;

// This optional, derived record is created only by a successful publication.
// Opening an older library does not migrate it or enable inference.
public sealed class CatalogIndex(LibraryDatabase db) : IIndexPublication
{
    static bool Exists(Tx tx)
    {
        if(tx.Number("SELECT count(*) FROM sqlite_schema WHERE name='index_pointer'")==0)return false;
        if(tx.Number("SELECT count(*) FROM sqlite_schema WHERE name='index_pointer' AND type='table' AND upper(sql) LIKE 'CREATE TABLE %'")!=1)
            throw new ReadFailure("invalid_index");
        return true;
    }

    static bool Valid(SealedIndex item,string library)
    {
        var g=item.Generation;
        return g.Scope.LibraryId==library && Guid.TryParseExact(g.Id,"N",out _) && g.Documents==g.Eligible &&
            g.Eligible>0 && g.Pictures>=0 && g.Pictures<=g.Documents && g.Space.Length==64 &&
            g.Space.All(char.IsAsciiHexDigit) && item.Seal.Length==64 && item.Seal.All(char.IsAsciiHexDigit);
    }

    internal static IndexPointer Current(Tx tx)
    {
        if(!Exists(tx))return IndexPointer.Empty;
        var body=tx.Text("SELECT body FROM index_pointer WHERE singleton=1 AND length(body)<=16384");
        if(body==null)
        {
            if(tx.Number("SELECT count(*) FROM index_pointer")!=0)throw new ReadFailure("invalid_index");
            return IndexPointer.Empty;
        }
        var value=Tx.Decode<IndexPointer>(body,16384);
        string library=tx.Stamp().LibraryId;
        if(!Guid.TryParseExact(value.Epoch,"N",out _) || value.Active==null || !Valid(value.Active,library) ||
            value.Previous!=null && (!Valid(value.Previous,library) || value.Previous.Generation.Id==value.Active.Generation.Id))
            throw new ReadFailure("invalid_index");
        return value;
    }

    internal static void Detach(Tx tx)
    {
        // Backups exclude rebuildable vectors. Never attach data from another library instance.
        if(Exists(tx)) tx.Exec("DELETE FROM index_pointer WHERE singleton=1");
    }

    public IndexPointer Read()=>db.Read(Current);
    public VectorScope CurrentScope=>VectorScope.From(db.Stamp);

    public void Switch(IndexPointer expected,SealedIndex next,CancellationToken ct)=>db.Write(tx=>
    {
        ct.ThrowIfCancellationRequested();
        var stamp=tx.Stamp();
        if(Current(tx)!=expected || next.Generation.Scope!=VectorScope.From(stamp) ||
            expected.Active?.Generation.Id==next.Generation.Id)throw new ReadFailure("stale_snapshot");
        if(!Valid(next,stamp.LibraryId))throw new ReadFailure("invalid_index");
        var current=new IndexPointer(Guid.NewGuid().ToString("N"),next,expected.Active);
        tx.Exec("CREATE TABLE IF NOT EXISTS index_pointer(singleton INTEGER PRIMARY KEY CHECK(singleton=1),body TEXT NOT NULL)");
        tx.Exec("INSERT OR REPLACE INTO index_pointer VALUES(1,$p0)",Tx.Encode(current));
        if(Current(tx)!=current)throw new ReadFailure("invalid_index");
        tx.Emit("index",current.Epoch);
        ct.ThrowIfCancellationRequested();
        return 0;
    });
}
