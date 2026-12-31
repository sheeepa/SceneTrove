using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Adapters.Storage;

internal sealed class ScanJournal(LibraryDatabase database)
{
    static ScanLease? Get(Tx tx,string source) =>
        tx.All("SELECT op,source,rev,phase,step,seen,blocked,updated FROM scans WHERE source=$p0",
            r=>new ScanLease(r.GetString(0),r.GetString(1),r.GetInt64(2),r.GetString(3),r.GetInt64(4),
                r.GetInt32(5),r.GetInt32(6),r.GetInt32(7)),source).SingleOrDefault();

    static void Validate(Tx tx,ScanLease expected)
    {
        var root=RootStore.Require(tx,expected.SourceId);
        if (!root.Linked || !root.Online || root.Revision!=expected.Revision || expected.State!="scanning" ||
            expected!=Get(tx,expected.SourceId)) throw new ReadFailure("stale_lease");
    }

    internal ScanLease Begin(LinkedRoot root,string operation) => database.Write(tx=>
    {
        if (!Guid.TryParseExact(operation,"N",out _)) throw new ReadFailure("invalid_operation");
        var current=RootStore.Require(tx,root.Id);
        if (current.Revision!=root.Revision || !current.Linked || !current.Online)
            throw new ReadFailure("stale_snapshot");
        if (tx.Text("SELECT source FROM scans WHERE op=$p0",operation) is {} other && other!=root.Id)
            throw new ReadFailure("operation_mismatch");
        string digest=Tx.Digest(new {root.Id,root.Revision});
        var accepted=tx.Receipt(operation,"scan",digest);
        var old=Get(tx,root.Id);
        if (old?.Operation==operation && old.Revision==root.Revision) return old;
        if (accepted!=null) throw new ReadFailure("stale_lease");
        if (old?.State=="scanning") throw new ReadFailure("busy");
        // Restarts always enumerate again. Staged observations can be reused after rechecking file identities.
        if (old?.Revision!=current.Revision) tx.Exec("DELETE FROM scan_files WHERE source=$p0",root.Id);
        tx.Exec("""
            INSERT INTO scans VALUES($p0,$p1,$p2,'scanning',0,0,0,0) ON CONFLICT(source) DO UPDATE SET
                op=excluded.op,rev=excluded.rev,phase='scanning',step=0,seen=0,blocked=0,updated=0
            """,root.Id,operation,root.Revision);
        tx.Record(operation,"scan",digest,root.Id);
        tx.Exec("UPDATE roots SET phase='scanning',seen=0 WHERE id=$p0",root.Id);
        tx.Emit("jobs",operation);
        return Get(tx,root.Id)!;
    });

    static void InsertBatch(Tx tx,ScanLease lease,SourceFile[] additions,Publication batch)
    {
        var members=batch.Packs.Select(p=>p.Id).ToHashSet();
        var files=additions.ToHashSet();
        if (batch.Missing.Length!=0 || batch.Assets.Length==0 || batch.Packs.Length!=members.Count ||
            batch.Packs.Any(p=>p.SourceId!=lease.SourceId || p.Hidden || p.Paused) ||
            batch.Assets.Any(a=>a.SourceId!=lease.SourceId || a.Revision!=1 || !members.Contains(a.PackId) ||
                !files.Remove(a.File))) throw new ReadFailure("invalid_catalog");
        foreach (var pack in batch.Packs)
            if (tx.Exec("""
                INSERT INTO packs VALUES($p0,$p1,$p2,1) ON CONFLICT(id) DO UPDATE SET
                    body=CASE WHEN packs.live=1 THEN packs.body ELSE excluded.body END,live=1
                    WHERE packs.source=excluded.source
                """,pack.Id,lease.SourceId,Tx.Encode(pack))!=1) throw new ReadFailure("identity_conflict");
        foreach (var asset in batch.Assets)
            if (tx.Exec("INSERT OR IGNORE INTO files VALUES($p0,$p1,1,$p2,1)",
                asset.Id,lease.SourceId,Tx.Encode(asset))!=1) throw new ReadFailure("identity_conflict");
        tx.Exec("UPDATE scans SET updated=updated+$p0 WHERE source=$p1",batch.Assets.Length,lease.SourceId);
        tx.Exec("UPDATE roots SET files=files+$p0 WHERE id=$p1",batch.Assets.Length,lease.SourceId);
        tx.Emit("append",lease.SourceId,catalog:true,appendOnly:true);
    }

    internal ScanLease Checkpoint(ScanLease expected,SourceFile[] additions,int blocked,string state,Publication? visible=null) =>
        database.Write(tx=>
        {
            Validate(tx,expected);
            if (state is not ("scanning" or "paused" or "failed") || additions.Length>128 || blocked<0)
                throw new ReadFailure("invalid_checkpoint");
            foreach(var file in additions)
                tx.Exec("INSERT OR REPLACE INTO scan_files VALUES($p0,$p1,$p2)",expected.SourceId,file.Key,Tx.Encode(file));
            if (visible!=null)
            {
                if(state!="scanning") throw new ReadFailure("invalid_checkpoint");
                InsertBatch(tx,expected,additions,visible);
            }
            int seen=checked(expected.Seen+additions.Length+blocked);
            tx.Exec("UPDATE scans SET step=step+1,seen=$p0,blocked=blocked+$p1,phase=$p2 WHERE source=$p3",
                seen,blocked,state,expected.SourceId);
            tx.Exec("UPDATE roots SET phase=$p0,seen=$p1 WHERE id=$p2",state,seen,expected.SourceId);
            if (state!="scanning") tx.Emit("jobs",expected.Operation);
            return Get(tx,expected.SourceId)!;
        });

    internal SourceFile[] Staged(ScanLease current) => database.Read(tx=>
    {
        Validate(tx,current);
        return tx.All("SELECT body FROM scan_files WHERE source=$p0",r=>Tx.Decode<SourceFile>(r.GetString(0)),current.SourceId);
    });

    internal ScanLease Publish(ScanLease expected,Publication result) => database.Write(tx=>
    {
        Validate(tx,expected);
        string source=expected.SourceId;
        var members=result.Packs.Select(p=>p.Id).ToHashSet();
        if (members.Count!=result.Packs.Length || result.Packs.Any(p=>p.SourceId!=source) ||
            result.Assets.Any(a=>a.SourceId!=source || !members.Contains(a.PackId)) ||
            result.Assets.DistinctBy(a=>a.Id).Count()!=result.Assets.Length) throw new ReadFailure("invalid_catalog");
        foreach(var id in result.Changed.Concat(result.Missing).Distinct())
            tx.Exec("INSERT OR IGNORE INTO versions SELECT id,rev,body FROM files WHERE id=$p0 AND source=$p1",id,source);
        tx.Exec("UPDATE files SET live=0 WHERE source=$p0",source);
        tx.Exec("UPDATE packs SET live=0 WHERE source=$p0",source);
        foreach(var pack in result.Packs)
            if (tx.Exec("""
                INSERT INTO packs VALUES($p0,$p1,$p2,1) ON CONFLICT(id) DO UPDATE SET
                  body=excluded.body,live=1 WHERE packs.source=excluded.source
                """,pack.Id,source,Tx.Encode(pack))!=1) throw new ReadFailure("identity_conflict");
        foreach(var asset in result.Assets)
            if (tx.Exec("""
                INSERT INTO files VALUES($p0,$p1,$p2,$p3,1) ON CONFLICT(id) DO UPDATE SET
                  rev=excluded.rev,body=excluded.body,live=1 WHERE files.source=excluded.source AND files.rev<=excluded.rev
                """,asset.Id,source,asset.Revision,Tx.Encode(asset))!=1) throw new ReadFailure("identity_conflict");
        int updated=checked(expected.Updated+result.Changed.Length+result.Missing.Length);
        tx.Exec("""
            UPDATE roots SET phase='complete',files=$p0,last_check=$p1,rev=rev+1 WHERE id=$p2
            """,result.Assets.Length,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),source);
        tx.Exec("UPDATE scans SET phase='complete',rev=rev+1,updated=$p0,step=step+1 WHERE source=$p1",updated,source);
        tx.Exec("DELETE FROM scan_files WHERE source=$p0",source);
        if (result.AppendOnly && !result.ScopeChanged && result.Missing.Length==0 && updated>0)
            tx.Emit("append",source,catalog:true,appendOnly:true);
        else tx.Emit(result.ScopeChanged?"scope":updated>0?"catalog":"jobs",source,result.ScopeChanged,updated>0);
        return Get(tx,source)!;
    });
}
