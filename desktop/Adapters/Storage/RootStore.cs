using Microsoft.Data.Sqlite;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.Adapters.Storage;

public sealed class RootStore(LibraryDatabase database) : IRootStore
{
    internal static LinkedRoot Map(SqliteDataReader r) => new(r.GetString(0),r.GetString(1),r.GetString(2),
        r.GetString(3),r.GetBoolean(4),r.GetBoolean(5),r.GetBoolean(6),r.GetInt64(7),r.GetString(8),
        r.GetInt64(9),r.GetInt32(10),r.GetInt32(11));
    internal static LinkedRoot Require(Tx tx,string id) => tx.All("SELECT * FROM roots WHERE id=$p0",Map,id)
        .SingleOrDefault() ?? throw new ReadFailure("not_available");

    public LinkedRoot[] Roots() => database.Read(tx=>tx.All("SELECT * FROM roots ORDER BY label,id",Map));
    public long Sequence => database.Read(tx=>tx.Number("SELECT max(seq) FROM events"));

    internal static void Add(Tx tx,LinkedRoot root) =>
        tx.Exec("INSERT INTO roots VALUES($p0,$p1,$p2,$p3,1,1,1,1,'ready',0,0,0)",
            root.Id,root.Path,root.Identity,root.Name);

    public LinkedRoot Link(LinkedRoot root,CatalogStamp stamp,string operation) => database.Write(tx=>
    {
        var digest=Tx.Digest(root);
        if (tx.Receipt(operation,"link",digest) is {} prior) return Tx.Decode<LinkedRoot>(prior);
        tx.Require(stamp);
        Add(tx,root);
        tx.Record(operation,"link",digest,Tx.Encode(root));
        tx.Emit("scope",root.Id,scope:true);
        return root;
    });

    public LinkedRoot SetLink(string sourceId,long expected,bool enabled,string operation) => database.Write(tx=>
    {
        var digest=Tx.Digest(new {sourceId,expected,enabled});
        if (tx.Receipt(operation,"link-change",digest) is {} prior) return Tx.Decode<LinkedRoot>(prior);
        var current=Require(tx,sourceId);
        if (current.Revision!=expected || current.Linked==enabled && (!enabled || current.Online) || current.Phase=="scanning")
            throw new ReadFailure("stale_snapshot");
        tx.Exec("""
            UPDATE roots SET linked=$p0,online=$p0,rev=rev+1,phase=$p1 WHERE id=$p2
            """,enabled,enabled?"ready":"disconnected",sourceId);
        // Restoring a source does not make historical entries visible until a verified scan publishes them.
        tx.Exec("UPDATE files SET live=0 WHERE source=$p0",sourceId);
        tx.Exec("UPDATE packs SET live=0 WHERE source=$p0",sourceId);
        tx.Exec("DELETE FROM scan_files WHERE source=$p0",sourceId);
        tx.Exec("DELETE FROM scans WHERE source=$p0",sourceId);
        tx.Emit("scope",sourceId,scope:true);
        var result=Require(tx,sourceId);
        tx.Record(operation,"link-change",digest,Tx.Encode(result));
        return result;
    });

    public void Presence(string sourceId,bool online,long revision) => database.Write(tx=>
    {
        if (tx.Exec("""
            UPDATE roots SET online=$p0,rev=rev+1,phase=$p1 WHERE id=$p2 AND linked=1 AND online<>$p0 AND rev=$p3
            """,online,online?"ready":"offline",sourceId,revision)==1)
        {
            tx.Exec("UPDATE scans SET phase='paused' WHERE source=$p0 AND phase='scanning'",sourceId);
            if (online)
            {
                tx.Exec("UPDATE files SET live=0 WHERE source=$p0",sourceId);
                tx.Exec("UPDATE packs SET live=0 WHERE source=$p0",sourceId);
            }
            tx.Emit("scope",sourceId,scope:true);
        }
        return 0;
    });

    public EventSlice Events(long after) => database.Read(tx=>
    {
        long last=tx.Number("SELECT max(seq) FROM events");
        if (after<0 || after>last || last-after>1024) return new EventSlice(last,true,[]);
        var events=tx.All("SELECT seq,topic,subject,revision FROM events WHERE seq>$p0 ORDER BY seq LIMIT 128",
            r=>new LibraryEvent(r.GetInt64(0),r.GetString(1),r.GetString(2),r.GetInt64(3)),after);
        return new EventSlice(events.LastOrDefault()?.Sequence??after,false,events);
    });
}
