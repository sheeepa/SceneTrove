using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;
namespace SceneTrove.Adapters.Storage;

// The consumer advances in the same transaction that records the replacement work.
// A lost wake-up or a repeated delivery therefore cannot lose a request or start it twice.
public sealed class JobJournal(LibraryDatabase db) : IJobJournal
{
    static QueuedIndex Get(Tx tx)
    {
        string? data=tx.Text("SELECT body FROM index_work WHERE singleton=1");
        return data==null?new("idle",null,null,null,0,null,0,new(false,"gem",false)):Tx.Decode<QueuedIndex>(data);
    }
    static QueuedIndex Save(Tx tx,QueuedIndex row)
    {
        tx.Exec("INSERT OR REPLACE INTO index_work VALUES(1,$p0)",Tx.Encode(row));
        return row;
    }
    public QueuedIndex Inspect() => db.Read(Get);

    public QueuedIndex Recover() => db.Write(tx=>
    {
        var before=Get(tx);
        return before.State is "running" or "pausing" ?
            Save(tx,before with {State="paused",Problem="interrupted"}) : before;
    });

    public QueuedIndex Configure(IndexPreference preference)=>db.Write(tx=>
    {
        var before=Get(tx);
        if (before.State=="running") throw new ReadFailure("busy");
        if (string.IsNullOrWhiteSpace(preference.Profile) || preference.Profile.Length>160)
            throw new ReadFailure("invalid_input");
        var next=before with {Settings=preference};
        if (!preference.Automatic && next.State=="queued") next=next with {State="paused"};
        return Save(tx,next);
    });

    public QueuedIndex Tick(bool rebuild=false)=>db.Write(tx=>
    {
        var job=Get(tx);
        if (job.State=="running") return job;
        var stamp=tx.Stamp();
        long last=tx.Number("SELECT coalesce(max(seq),0) FROM events");
        long seen=tx.Number("SELECT through_seq FROM consumers WHERE name='search'");
        if (last==seen && !rebuild) return job;
        bool dirty=last<seen || tx.Number("""
            SELECT EXISTS(SELECT 1 FROM events WHERE seq>$p0 AND topic IN ('scope','catalog'))
            """,seen)!=0;
        var result=job with {Sequence=last};
        if (rebuild || dirty && job.Settings.Automatic && job.State is not ("paused" or "cancelled" or "failed"))
            result=result with {Operation=Guid.NewGuid().ToString("N"), State="queued",
                Scope=stamp.ScopeEpoch,Catalog=stamp.CatalogRev,Problem=null,Attempts=0};
        tx.Exec("INSERT OR REPLACE INTO consumers VALUES('search',$p0)",last);
        return Save(tx,result);
    });

    public QueuedIndex Start(string operation,CatalogStamp stamp) => db.Write(tx=>
    {
        tx.Require(stamp);
        var job=Get(tx);
        if (job.Operation!=operation || job.State!="queued" || job.Scope!=stamp.ScopeEpoch || job.Catalog!=stamp.CatalogRev)
            throw new ReadFailure("stale_lease");
        return Save(tx,job with {State="running",Attempts=job.Attempts+1});
    });
    public void Finish(string operation,string state,string? problem) => db.Write(tx=>
    {
        var job=Get(tx);
        if (job.Operation!=operation || job.State!="running") return 0;
        if (state=="complete") tx.Emit("index",operation);
        Save(tx,job with {State=state,Problem=problem});
        return 0;
    });

    public void Hold(string next) => db.Write(tx=>
    {
        var job=Get(tx);
        if (job.State=="running") throw new ReadFailure("busy");
        if (next is not ("paused" or "cancelled")) throw new ReadFailure("invalid_input");
        Save(tx,job with {State=next,Problem=null});
        return 0;
    });

    public void Abandon(string sourceId,long revision)=>db.Write(tx=>
    {
        var root=RootStore.Require(tx,sourceId);
        if(root.Revision!=revision || root.Phase is not ("paused" or "failed" or "ready")) throw new ReadFailure("stale_lease");
        tx.Exec("DELETE FROM scan_files WHERE source=$p0",sourceId);
        tx.Exec("DELETE FROM scans WHERE source=$p0",sourceId);
        tx.Exec("UPDATE roots SET phase='cancelled',seen=0,rev=rev+1 WHERE id=$p0",sourceId);
        tx.Emit("jobs",sourceId);
        return 0;
    });
}
