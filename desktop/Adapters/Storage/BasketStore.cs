using Microsoft.Data.Sqlite;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Storage;

public sealed record BasketState(long Version,AssetReference[] Items);
public sealed record BasketOperation(string Library,string Principal,string Label,string Range,string Request,
    string Input,string Plan);
public sealed record BasketDelta(AssetReference Asset,int Position);
public sealed record BasketChange(BasketOperation Operation,long Version,bool Insert,BasketDelta[] Members);

// Application data only. An operation writes the ordered reference set and its receipt in one transaction.
// No source name, path, thumbnail, catalog connection or client credential is persisted here.
public sealed class BasketStore : IDisposable
{
    readonly Lock gate=new();
    readonly SqliteConnection connection;
    const int Limit=4096;

    public BasketStore(string filename,bool fresh)
    {
        if (!Path.IsPathFullyQualified(filename) || Path.GetFileName(filename)!="Basket.sqlite" ||
            new FileInfo(filename) is not {Exists:true,LinkTarget:null}) throw new ReadFailure("unsafe_path");
        connection=new(new SqliteConnectionStringBuilder
        {
            DataSource=filename,Mode=SqliteOpenMode.ReadWrite,Cache=SqliteCacheMode.Private,
            Pooling=false,DefaultTimeout=2
        }.ToString());
        try
        {
            connection.Open();
            var setup=new Tx(connection,null,"","");
            setup.Exec("PRAGMA trusted_schema=OFF; PRAGMA temp_store=MEMORY; PRAGMA synchronous=FULL;");
            if (fresh) Run(false,tx=>
            {
                tx.Exec("""
                    CREATE TABLE basket(singleton INTEGER PRIMARY KEY CHECK(singleton=1),version INTEGER NOT NULL,refs TEXT NOT NULL);
                    INSERT INTO basket VALUES(1,0,'[]');
                    CREATE TABLE applied(key TEXT PRIMARY KEY,lib TEXT NOT NULL,principal TEXT NOT NULL,
                        label TEXT NOT NULL,request TEXT NOT NULL,digest TEXT NOT NULL,body TEXT NOT NULL);
                    CREATE INDEX owner ON applied(lib,principal);
                    CREATE TABLE adopted(lib TEXT PRIMARY KEY);
                    PRAGMA application_id=1398030897;
                    PRAGMA user_version=1;
                    """);
                return true;
            });
            if (setup.Number("PRAGMA application_id")!=1398030897 || setup.Number("PRAGMA user_version")!=1 ||
                setup.Text("PRAGMA quick_check(1)")!="ok" ||
                setup.Number("SELECT count(*) FROM sqlite_schema WHERE type IN ('view','trigger')")!=0)
                throw new ReadFailure("invalid_record");
            _=State();
        }
        catch(Exception e) when(e is SqliteException or System.Text.Json.JsonException or InvalidCastException)
        {
            connection.Dispose();
            throw new ReadFailure("invalid_record");
        }
        catch { connection.Dispose(); throw; }
    }

    T Run<T>(bool read,Func<Tx,T> action)
    {
        lock (gate)
        {
            try
            {
                using var transaction=connection.BeginTransaction(deferred:read);
                var value=action(new Tx(connection,transaction,"",""));
                transaction.Commit();
                return value;
            }
            catch(SqliteException e) { throw new ReadFailure(e.SqliteErrorCode is 5 or 6?"busy":"invalid_record"); }
        }
    }

    static bool Key(string? value)=>Guid.TryParseExact(value,"N",out var token) && token!=Guid.Empty;
    static void Validate(AssetReference[] items)
    {
        if(items.Length>Limit) throw new ReadFailure("over_budget");
        if (items.Distinct().Count()!=items.Length || items.Any(a=>!Key(a.LibraryId) || !Key(a.AssetId) ||
            !long.TryParse(a.Revision,out var revision) || revision<=0)) throw new ReadFailure("invalid_record");
    }

    static BasketState Load(Tx tx)
    {
        var data=tx.All("SELECT version,refs FROM basket WHERE singleton=1 AND length(refs)<=1048576",
            r=>new BasketState(r.GetInt64(0),Tx.Decode<AssetReference[]>(r.GetString(1),1<<20)));
        if(data is not [{Version:>=0}]) throw new ReadFailure("invalid_record");
        Validate(data[0].Items);
        return data[0];
    }

    static string Index(BasketOperation value)
    {
        if(!Key(value.Library) || !Key(value.Request) || (value.Principal!="desktop" && !Key(value.Principal)) ||
            value.Label.Length>64 || value.Range.Length>128) throw new ReadFailure("invalid_input");
        return Tx.Digest(new {value.Library,value.Principal,value.Range,value.Request});
    }

    static BasketChange? Find(Tx tx,BasketOperation who)
    {
        var key=Index(who);
        if(tx.Text("SELECT body FROM applied WHERE key=$p0",key) is not {} raw) return null;
        var receipt=Tx.Decode<BasketChange>(raw,1<<20);
        if(Index(receipt.Operation)!=key || Tx.Digest(receipt)!=tx.Text("SELECT digest FROM applied WHERE key=$p0",key))
            throw new ReadFailure("invalid_record");
        if (who.Input!="" && who.Input!=receipt.Operation.Input ||
            who.Plan!="" && who.Plan!=receipt.Operation.Plan) throw new ReadFailure("operation_mismatch");
        return receipt;
    }

    public long Version=>Run(true,tx=>tx.Number("SELECT version FROM basket WHERE singleton=1"));
    public BasketState State()=>Run(true,Load);
    public BasketChange? Find(BasketOperation who)=>Run(true,tx=>Find(tx,who));
    public (string Id,string Label)[] Owners(string library)=>Run(true,tx=>tx.All("""
        SELECT principal,label FROM applied WHERE lib=$p0 AND principal<>'desktop' AND label<>''
        GROUP BY principal ORDER BY max(rowid) DESC LIMIT 64
        """,r=>(r.GetString(0),r.GetString(1)),library));

    static void Write(Tx tx,long expected,AssetReference[] next)
    {
        Validate(next);
        if(tx.Exec("UPDATE basket SET version=$p0,refs=$p1 WHERE version=$p2 AND singleton=1",
            checked(expected+1),Tx.Encode(next),expected)!=1) throw new ReadFailure("stale_snapshot");
    }

    // A previous edition's local list is an input to a single adoption. Leave the old copy intact for rollback.
    public void Adopt(string library,AssetReference[] legacy)
    {
        if(legacy.Length==0) return;
        if(legacy.Any(a=>a.LibraryId!=library)) throw new ReadFailure("invalid_record");
        Run(false,tx=>
        {
            if(tx.Exec("INSERT OR IGNORE INTO adopted VALUES($p0)",library)==0) return false;
            var current=Load(tx);
            Write(tx,current.Version,current.Items.Union(legacy).ToArray());
            return true;
        });
    }

    public BasketChange Apply(BasketOperation who,BasketState expected,AssetReference[] next,
        bool insert,BasketDelta[] changed,Action guard)=>Run(false,tx=>
    {
        guard();
        if (Find(tx,who)!=null) throw new ReadFailure("stale_snapshot");
        var before=Load(tx);
        if (expected.Version!=before.Version || !expected.Items.SequenceEqual(before.Items))
            throw new ReadFailure("stale_snapshot");
        var diff=insert?next.Except(before.Items):before.Items.Except(next);
        if (changed.Length>Limit || changed.Length!=Math.Abs(next.Length-before.Items.Length) ||
            !diff.ToHashSet().SetEquals(changed.Select(d=>d.Asset)) ||
            changed.Any(d=>d.Position<0 || d.Position>Limit) || !Key(who.Plan) || who.Input.Length!=64)
            throw new ReadFailure("invalid_input");
        Write(tx,before.Version,next);
        var receipt=new BasketChange(who,before.Version+1,insert,changed);
        tx.Exec("INSERT INTO applied VALUES($p0,$p1,$p2,$p3,$p4,$p5,$p6)",Index(who),who.Library,who.Principal,
            who.Label,who.Request,Tx.Digest(receipt),Tx.Encode(receipt));
        guard();
        return receipt;
    });

    public void Dispose() { lock(gate) connection.Dispose(); }
}
