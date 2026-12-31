using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.Adapters.Storage;

// Filesystem steps never take place in a transaction. The final registration and receipt are indivisible.
public sealed class CopyJournal(LibraryDatabase database) : ICopyJournal
{
    const string Kind = "local-files-v1";

    static CopyBatch? Read(Tx tx, string id)
    {
        if (tx.Receipt(id, Kind, null) is not {} text) return null;
        var batch = Tx.Decode<CopyBatch>(text, 8 << 20);
        if (batch.Library != tx.Stamp().LibraryId || batch.Operation != id ||
            tx.Receipt(id, Kind, Tx.Digest(batch)) != text) throw new ReadFailure("invalid_record");
        return batch;
    }

    public CopyBatch? Find(string operation) => database.Read(tx => Read(tx, operation));

    public CopyBatch[] Recent() => database.Read(tx =>
        tx.All("SELECT id FROM operations WHERE kind=$p0 ORDER BY rowid DESC LIMIT 100", r=>r.GetString(0), Kind)
            .Select(id => Read(tx, id)!).ToArray());

    public void Begin(CopyBatch batch, CatalogStamp expected) => database.Write(tx =>
    {
        tx.Require(expected);
        if (Read(tx,batch.Operation)!=null || batch.Step!="intent" || batch.Library!=expected.LibraryId ||
            batch.Entries.Length is < 1 or > 2048 || Tx.Encode(batch).Length > 2 << 20)
            throw new ReadFailure("operation_mismatch");
        tx.Record(batch.Operation,Kind,Tx.Digest(batch),Tx.Encode(batch));
        tx.Emit("transfer",batch.Operation);
        return 0;
    });

    public void Advance(CopyBatch previous, CopyBatch next, CatalogStamp expected, LinkedRoot? root=null) =>
        database.Write(tx =>
    {
        tx.Require(expected);
        if (previous.Operation!=next.Operation || previous.Library!=next.Library ||
            (previous.Step,next.Step) is not (("intent","writing") or ("writing","verified") or ("verified","complete")) ||
            (next.Step=="complete" && next.SourceId!=null) != (root!=null))
            throw new ReadFailure("operation_mismatch");
        if (tx.Exec("UPDATE operations SET digest=$p0,result=$p1 WHERE id=$p2 AND kind=$p3 AND digest=$p4",
            Tx.Digest(next),Tx.Encode(next),next.Operation,Kind,Tx.Digest(previous))!=1)
            throw new ReadFailure("operation_mismatch");
        if (root==null) tx.Emit("transfer",next.Operation);
        if (root!=null)
        {
            if (root.Id!=next.SourceId || root.Identity!=next.FolderIdentity || root.Name!=next.Leaf)
                throw new ReadFailure("invalid_record");
            RootStore.Add(tx,root);
            tx.Emit("scope",root.Id,scope:true);
        }
        return 0;
    });
}
