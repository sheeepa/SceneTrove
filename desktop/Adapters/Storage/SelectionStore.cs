using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Selection.Contracts;

namespace SceneTrove.Adapters.Storage;

public sealed class SelectionStore(LibraryDatabase db) : ISelectionStore
{
    public SelectionRecord Get() => db.Read(tx=>
        DocumentStore.Read(tx,"selections").Data is {} data ? Tx.Decode<SelectionRecord>(data) : SelectionRecord.Empty);

    public Annotations Notes() => db.Read(tx=>
        DocumentStore.Read(tx,"annotations").Data is {} data ? Tx.Decode<Annotations>(data) : new Annotations(0,[]));

    public SelectionReceipt? Find(string operation,string? digest) => db.Read(tx=>
        tx.Receipt(operation,"selection",digest) is {} prior ? Tx.Decode<SelectionReceipt>(prior) : null);

    public SelectionReceipt Save(CatalogStamp stamp,SelectionRecord expected,SelectionRecord next,long revision,
        string[] accepted,string operation,string digest) => db.Write(tx=>
    {
        tx.Require(stamp);
        if (tx.Receipt(operation,"selection",digest) is {} prior) return Tx.Decode<SelectionReceipt>(prior);
        var (version,body)=DocumentStore.Read(tx,"selections");
        if ((body??Tx.Encode(SelectionRecord.Empty))!=Tx.Encode(expected)) throw new ReadFailure("stale_snapshot");
        DocumentStore.Save(tx,"selections",version,checked(version+1),Tx.Encode(next));
        var result=new SelectionReceipt(revision,tx.Emit("selection",operation),accepted);
        tx.Record(operation,"selection",digest,Tx.Encode(result));
        return result;
    });

    public SelectionReceipt Annotate(CatalogStamp stamp,Annotations next,bool composition,string operation,
        string digest) => db.Write(tx=>
    {
        tx.Require(stamp);
        if (tx.Receipt(operation,"selection",digest) is {} prior) return Tx.Decode<SelectionReceipt>(prior);
        DocumentStore.Save(tx,"annotations",next.Version-1,next.Version,Tx.Encode(next));
        var result=new SelectionReceipt(next.Version,tx.Emit(composition?"scope":"catalog",operation,
            scope:composition,catalog:true),[]);
        tx.Record(operation,"selection",digest,Tx.Encode(result));
        return result;
    });
}
