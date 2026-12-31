using System.Text;
using Microsoft.Data.Sqlite;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Contracts;

namespace SceneTrove.Adapters.Storage;

// The two journals deliberately use distinct commits. Simulating a lost reply must not
// allow the coordinator to infer success from the send or re-execute an unknown action.
public sealed class TrialLedger : ITrialLedger,IDisposable
{
    public const int Identity=0x53544431;
    readonly SqliteConnection db;
    readonly Lock gate=new();
    public TrialLedger(string file,bool fresh)
    {
        if(!Path.IsPathFullyQualified(file) || Path.GetFileName(file)!="Delivery.sqlite" ||
           new FileInfo(file) is not {Exists:true,LinkTarget:null})throw new ReadFailure("unsafe_path");
        db=new(new SqliteConnectionStringBuilder {DataSource=file,Mode=SqliteOpenMode.ReadWrite,
            Cache=SqliteCacheMode.Private,Pooling=false,DefaultTimeout=2}.ToString());
        try
        {
            db.Open();
            var setup=new Tx(db,null,"","");
            setup.Exec("PRAGMA trusted_schema=OFF; PRAGMA temp_store=MEMORY; PRAGMA synchronous=FULL;");
            if(fresh)Run(false,tx=>
            {
                tx.Exec("""
                    CREATE TABLE targets(id TEXT PRIMARY KEY,descriptor TEXT NOT NULL,version INTEGER NOT NULL,
                        objects TEXT NOT NULL,pending TEXT);
                    CREATE TABLE requests(seq INTEGER PRIMARY KEY AUTOINCREMENT,id TEXT NOT NULL UNIQUE,
                        project TEXT NOT NULL,body TEXT NOT NULL);
                    CREATE TABLE sources(op TEXT NOT NULL,library TEXT NOT NULL,PRIMARY KEY(op,library));
                    CREATE INDEX history ON sources(library,op);
                    CREATE TABLE replies(op TEXT NOT NULL,item INTEGER NOT NULL,result TEXT NOT NULL,
                        PRIMARY KEY(op,item));
                    PRAGMA application_id=0x53544431;
                    PRAGMA user_version=1;
                    """);
                return 0;
            });
            if(setup.Number("PRAGMA application_id")!=Identity || setup.Number("PRAGMA user_version")!=1 ||
               setup.Text("PRAGMA quick_check(1)")!="ok" ||
               setup.Number("SELECT count(*) FROM sqlite_schema WHERE type IN ('trigger','view')")!=0)
                throw new ReadFailure("invalid_record");
        }
        catch{db.Dispose();throw;}
    }

    static string Encode<T>(T data)
    {
        string text=Tx.Encode(data);
        if(Encoding.UTF8.GetByteCount(text)>4<<20)throw new ReadFailure("over_budget");
        return text;
    }
    T Run<T>(bool read,Func<Tx,T> action)
    {
        lock(gate)
        {
            try
            {
                using var transaction=db.BeginTransaction(deferred:read);
                var value=action(new Tx(db,transaction,"",""));
                transaction.Commit();
                return value;
            }
            catch(SqliteException e){throw new ReadFailure(e.SqliteErrorCode is 5 or 6?"busy":"invalid_record");}
            catch(System.Text.Json.JsonException){throw new ReadFailure("invalid_record");}
        }
    }

    public void Dispose(){lock(gate)db.Dispose();}

    public void Register(ProjectTarget target)=>Run(false,tx=>
    {
        if(!target.Simulated || target.Generation!=1 || !Guid.TryParseExact(target.Project,"N",out _))
            throw new ReadFailure("invalid_input");
        if(tx.Number("SELECT count(*) FROM targets")>=256)throw new ReadFailure("limit_exceeded");
        return tx.Exec("INSERT INTO targets VALUES($p0,$p1,1,'[]',NULL)",target.Project,Encode(target with {Session=""}));
    });

    public ProjectTarget[] Known()=>Run(true,tx=>tx.All("SELECT descriptor,version FROM targets ORDER BY rowid DESC",
        r=>Tx.Decode<ProjectTarget>(r.GetString(0)) with {Generation=r.GetInt64(1)}));
    static TrialState Read(Tx tx,string id)
    {
        var value=tx.All("SELECT descriptor,version,objects,pending FROM targets WHERE id=$p0",r=>
            new TrialState(Tx.Decode<ProjectTarget>(r.GetString(0)) with {Generation=r.GetInt64(1)},
                Tx.Decode<ProjectObject[]>(r.GetString(2)),r.IsDBNull(3)?null:r.GetString(3)),id).SingleOrDefault();
        if(value==null || !value.Target.Simulated || value.Target.Project!=id || value.Objects.Any(t=>t.Project!=id))
            throw new ReadFailure("not_available");
        return value;
    }
    public TrialState Read(string id)=>Run(true,tx=>Read(tx,id));

    static TrialOperation? Lookup(Tx tx,string id)
    {
        string? data=tx.Text("SELECT body FROM requests WHERE id=$p0",id);
        if(data==null)return null;
        var op=Tx.Decode<TrialOperation>(data);
        if(op.Id!=id || op.Items.Length is 0 or >2048 || op.Items.Where((p,i)=>p.Id!=i).Any())
            throw new ReadFailure("invalid_record");
        return op;
    }
    public TrialOperation? Lookup(string id)=>Run(true,tx=>Lookup(tx,id));
    public TrialOperation[] History(string project,string library)=>Run(true,tx=>tx.All("""
        SELECT r.body FROM requests r JOIN sources s ON r.id=s.op
        WHERE r.project=$p0 AND s.library=$p1 ORDER BY r.seq DESC LIMIT 32
        """,r=>Tx.Decode<TrialOperation>(r.GetString(0)),project,library));

    public TrialOperation Begin(TrialOperation op,long generation)=>Run(false,tx=>
    {
        if(!Guid.TryParseExact(op.Id,"N",out _) || op.Items.Length is 0 or >2048 || op.State!="running" ||
           op.Kind is not ("send" or "undo") || op.Items.Where((p,i)=>p.Id!=i).Any())throw new ReadFailure("invalid_input");
        if(Lookup(tx,op.Id) is {} earlier)
        {
            if(earlier.Intent!=op.Intent || earlier.Project!=op.Project || earlier.Actor!=op.Actor ||
               earlier.Kind!=op.Kind || earlier.Plan!=op.Plan)throw new ReadFailure("operation_mismatch");
            return earlier;
        }
        var project=Read(tx,op.Project);
        if(project.Pending!=null)throw new ReadFailure("reconcile_required");
        if(project.Target.Generation!=generation)throw new ReadFailure("stale_snapshot");
        tx.Exec("INSERT INTO requests(id,project,body) VALUES($p0,$p1,$p2)",op.Id,op.Project,Encode(op));
        foreach(var lib in op.Items.Select(p=>p.Source.LibraryId).Distinct())
            tx.Exec("INSERT INTO sources VALUES($p0,$p1)",op.Id,lib);
        tx.Exec("UPDATE targets SET pending=$p0 WHERE id=$p1",op.Id,op.Project);
        return op;
    });

    static TrialOperation Get(Tx tx,string id,int? i=null)
    {
        var op=Lookup(tx,id)??throw new ReadFailure("not_available");
        if(tx.Text("SELECT pending FROM targets WHERE id=$p0",op.Project)!=id ||
           i!=null && (i<0 || i>=op.Items.Length))throw new ReadFailure("operation_mismatch");
        return op;
    }
    static TrialOperation Update(Tx tx,TrialOperation op)
    {
        if(tx.Exec("UPDATE requests SET body=$p0 WHERE id=$p1",Encode(op),op.Id)!=1)
            throw new ReadFailure("operation_mismatch");
        return op;
    }

    public TrialOperation Sending(string id,int i)=>Run(false,tx=>
    {
        var op=Get(tx,id,i);
        if(op.State!="running" || op.Items[i].State!="planned" || op.Items.Any(r=>r.State=="sent"))
            throw new ReadFailure("operation_mismatch");
        op.Items[i]=op.Items[i] with {State="sent"};
        return Update(tx,op);
    });

    public void Receive(string id,int i,Func<TrialOperation,TrialItem,TrialState,(ProjectObject[] Objects,string State)> decide)
        =>Run(false,tx=>
    {
        var op=Get(tx,id,i);
        if(tx.Text("SELECT result FROM replies WHERE op=$p0 AND item=$p1",id,i)!=null)return 0;
        var target=Read(tx,op.Project);
        var output=decide(op,op.Items[i],target);
        if(output.State is not ("created" or "reused" or "removed" or "kept" or "blocked") ||
           output.Objects.Length>4096)throw new ReadFailure("invalid_record");
        tx.Exec("UPDATE targets SET objects=$p0,version=version+1 WHERE id=$p1",Encode(output.Objects),op.Project);
        return tx.Exec("INSERT INTO replies VALUES($p0,$p1,$p2)",id,i,output.State);
    });

    public TrialOperation Confirm(string id,int i,Func<TrialOperation,TrialItem,TrialState,string,bool> agrees)=>Run(false,tx=>
    {
        var op=Get(tx,id,i);
        if(op.Items[i].State!="sent")throw new ReadFailure("operation_mismatch");
        var state=tx.Text("SELECT result FROM replies WHERE op=$p0 AND item=$p1",id,i);
        if(state==null || !agrees(op,op.Items[i],Read(tx,op.Project),state))return op;
        op.Items[i]=op.Items[i] with {State=state};
        return Update(tx,op);
    });

    public TrialOperation Finish(string id,Func<TrialItem[],string> summary)=>Run(false,tx=>
    {
        var op=Get(tx,id);
        var items=op.Items.Select(r=>r.State=="planned"?r with {State="cancelled"}:r).ToArray();
        var state=summary(items);
        if((state=="unknown")!=items.Any(r=>r.State=="sent"))throw new ReadFailure("invalid_record");
        if(state!="unknown")tx.Exec("UPDATE targets SET pending=NULL WHERE id=$p0 AND pending=$p1",op.Project,id);
        return Update(tx,op with {Items=items,State=state});
    });
}
