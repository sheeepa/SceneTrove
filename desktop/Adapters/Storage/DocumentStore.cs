using System.Text;
using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Selection.Contracts;

namespace SceneTrove.Adapters.Storage;

// Typed endpoints only: table names below are constants chosen by the owner, never by a caller.
public sealed class DocumentStore(LibraryDatabase db) : IMetadataStore, ICollectionStore, IRightsStore, IEditReceipts
{
    const int Max = 4 * 1024 * 1024;
    internal static (long Version,string? Data) Read(Tx tx,string table,int budget=Max)
    {
        var row=tx.All($"SELECT rev,length(CAST(body AS BLOB)) FROM {table} WHERE singleton=1",
            r=>(Revision:r.GetInt64(0),Bytes:r.GetInt64(1))).SingleOrDefault();
        if (row.Bytes > budget) throw new ReadFailure("over_budget");
        return (row.Revision, row.Bytes>0?tx.Text($"SELECT body FROM {table} WHERE singleton=1"):null);
    }

    internal static void Save(Tx tx,string table,long expected,long version,string data,int budget=Max)
    {
        if (version!=checked(expected+1) || version<=0 || string.IsNullOrEmpty(data) ||
            Encoding.UTF8.GetByteCount(data)>budget) throw new ReadFailure("invalid_document");
        if (tx.Number($"SELECT rev FROM {table} WHERE singleton=1")!=expected) throw new ReadFailure("stale_snapshot");
        tx.Exec($"INSERT OR REPLACE INTO {table} VALUES(1,$p0,$p1)",version,data);
    }

    Task<T> Book<T>(CatalogStamp stamp,string table,T empty,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(db.Read(tx=>
        {
            tx.Require(stamp);
            var (_,data)=Read(tx,table);
            return data==null ? empty : Tx.Decode<T>(data);
        }));
    }

    public Task<MetadataBook> ReadMetadataAsync(CatalogStamp scope,CancellationToken ct) =>
        Task.FromResult(db.Read(tx=>
        {
            tx.Require(scope);
            return MetadataRows.Read(tx,ct);
        }));

    // Reuse search terms between pages and queries. Never retain notes, user fields,
    // proposals or unrelated historical rows in this projection.
    public sealed record Terms(string? Title,string? Category,string? Description,
        IReadOnlyList<string> Tags,IReadOnlyList<string> Aliases,bool ManualDescription);
    (CatalogStamp Stamp,IReadOnlyDictionary<AssetReference,Terms> Rows)? terms;

    public IReadOnlyDictionary<AssetReference,Terms> SearchTerms(CatalogStamp stamp,CancellationToken ct)=>db.Read(tx=>
    {
        ct.ThrowIfCancellationRequested();
        tx.Require(stamp);
        if(terms is {} cache && cache.Stamp==stamp)return cache.Rows;
        var rows=tx.All("""
            SELECT m.asset,m.rev,json_extract(m.body,'$.Title'),json_extract(m.body,'$.Category'),
                   json_extract(m.body,'$.Description'),json_extract(m.body,'$.Tags'),json_extract(m.body,'$.Aliases'),json_extract(m.body,'$.Manual')
            FROM metadata_rows m JOIN files f ON f.id=m.asset AND f.rev=m.rev AND f.live=1
            JOIN roots r ON r.id=f.source AND r.linked=1
            """,r=>
        {
            ct.ThrowIfCancellationRequested();
            string? Value(int i)=>r.IsDBNull(i)?null:r.GetString(i);
            var asset=new AssetReference(stamp.LibraryId,r.GetString(0),r.GetString(1));
            var value=new Terms(Value(2),Value(3),Value(4),
                Array.AsReadOnly(Tx.Decode<string[]>(r.GetString(5))),
                Array.AsReadOnly(Tx.Decode<AliasEntry[]>(r.GetString(6)).Select(a=>a.Alias).ToArray()),
                Tx.Decode<string[]>(r.GetString(7)).Contains("description"));
            return (asset,value);
        }).ToDictionary(x=>x.asset,x=>x.value);
        terms=(stamp,rows.AsReadOnly());
        return terms.Value.Rows;
    });

    public Task<string?> TitleAsync(CatalogStamp stamp,AssetReference asset,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(db.Read(tx=>
        {
            tx.Require(stamp);
            tx.Visible(asset,true);
            return tx.Text("SELECT json_extract(body,'$.Title') FROM metadata_rows WHERE asset=$p0 AND rev=$p1",
                asset.AssetId,asset.Revision);
        }));
    }

    internal static VocabularyBook Vocabulary(Tx tx)
    {
        var (version,text)=Read(tx,"vocabulary");
        if(version==0 && text==null)return VocabularyBook.Empty;
        var book=Tx.Decode<VocabularyBook>(text??throw new ReadFailure("invalid_record"));
        if(version<=0 || book.Version!=version || book.Library!=tx.Stamp().LibraryId ||
           book.Current==null || !Guid.TryParseExact(book.LastOperation,"N",out _))
            throw new ReadFailure("invalid_record");
        return book;
    }

    public VocabularyBook ReadVocabulary(CatalogStamp stamp)=>db.Read(tx=>
    {
        tx.Require(stamp);
        return Vocabulary(tx);
    });

    public void SaveVocabulary(CatalogStamp stamp,VocabularyBook next,CancellationToken ct)
    {
        if(next.Library!=stamp.LibraryId || next.Version<=0 || !Guid.TryParseExact(next.LastOperation,"N",out _))
            throw new ReadFailure("invalid_record");
        WriteBook(stamp,"vocabulary",next.Version-1,next.Version,next.LastOperation,Tx.Encode(next),ct);
    }

    internal static ProductBook Products(Tx tx)
    {
        var (version,text)=Read(tx,"products");
        if(text==null && version==0)return ProductBook.Empty;
        var value=Tx.Decode<ProductBook>(text??throw new ReadFailure("invalid_record"));
        if(value.Version!=version || value.Library!=tx.Stamp().LibraryId || value.Version<=0)
            throw new ReadFailure("invalid_record");
        return value;
    }

    public ProductBook ReadProducts(CatalogStamp stamp)=>db.Read(tx=>
    {
        tx.Require(stamp);
        return Products(tx);
    });

    public void SaveProducts(CatalogStamp stamp,ProductBook next,ApprovedEdit? approval,CancellationToken ct)
    {
        if(next.Library!=stamp.LibraryId || next.Version<1 || next.Anchor==null ||
            next.Anchor.Value.LibraryId!=stamp.LibraryId || !Guid.TryParseExact(next.LastOperation,"N",out _))
            throw new ReadFailure("invalid_input");
        if(approval is {} edit && (edit.Receipt.Target!=next.Anchor || edit.Receipt.Version!=next.Version ||
            edit.Receipt.Action!="organize_pack" || edit.Receipt.Principal.Id!=next.Actor ||
            edit.Receipt.Operation!=next.LastOperation || edit.Receipt.Scope!=next.Scope))
            throw new ReadFailure("operation_mismatch");
        WriteBook(stamp,"products",next.Version-1,next.Version,next.LastOperation,Tx.Encode(next),ct,approval:approval);
    }

    public Task<CollectionBook> ReadCollectionsAsync(CatalogStamp scope,CancellationToken ct) =>
        Book(scope,"collections",CollectionBook.Empty,ct);

    public Task SaveMetadataAsync(CatalogStamp scope,long expectedVersion,MetadataBook next,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (scope.LibraryId!=next.LibraryId) throw new ReadFailure("not_available");
        WriteBook(scope,"metadata",expectedVersion,next.Version,next.LastOperation,Tx.Encode(next),ct);
        return Task.CompletedTask;
    }

    const string ApprovedKind="approved-edit-v2";
    static string ReceiptKey(string library,string principal,string scope,string action,string request) =>
        Tx.Digest(new {library,principal,scope,action,request})[..32].ToLowerInvariant();

    public EditOwner[] Owners(CatalogStamp expected) => db.Read(tx=>
    {
        tx.Require(expected);
        return tx.All("""
            SELECT result FROM operations WHERE kind=$p0 AND length(result)<4096
            GROUP BY json_extract(result,'$.Principal.Id') ORDER BY max(rowid) DESC LIMIT 64
            """,r=>Tx.Decode<EditReceipt>(r.GetString(0),4096),ApprovedKind)
            .Where(r=>r.Target.LibraryId==expected.LibraryId && r.Principal.Label.Length is >0 and <=64 &&
                Guid.TryParseExact(r.Principal.Id,"N",out _)).Select(r=>r.Principal).ToArray();
    });

    public EditReceipt? FindEdit(CatalogStamp expected,string principal,string scope,string action,string request) =>
        db.Read(tx=>
        {
            tx.Require(expected);
            var key=ReceiptKey(expected.LibraryId,principal,scope,action,request);
            var json=tx.Receipt(key,ApprovedKind,null);
            if (json==null) return null;
            var result=Tx.Decode<EditReceipt>(json,4096);
            if (result.Principal.Id!=principal || result.Request!=request || result.Target.LibraryId!=expected.LibraryId ||
                result.Scope!=scope || result.Action!=action || tx.Receipt(key,ApprovedKind,Tx.Digest(result))!=json)
                throw new ReadFailure("not_available");
            tx.Visible(result.Target,cachedMetadata:true);
            return result;
        });

    public void SaveCollectionSelection(CatalogStamp stamp,SelectionRecord previous,SelectionRecord next,ApprovedEdit edit,
        CancellationToken ct)
    {
        var proof=edit.Receipt;
        if(proof.Action!="selection_collection" || proof.Target.LibraryId!=stamp.LibraryId ||
            next.Scenes.LastOrDefault() is not {Collection:true} added || added.Id!=proof.Operation ||
            added.Choices.Any(c=>c.Asset?.LibraryId!=stamp.LibraryId)) throw new ReadFailure("invalid_record");
        var existing=db.Read(tx=>Read(tx,"selections"));
        if((existing.Data??Tx.Encode(SelectionRecord.Empty))!=Tx.Encode(previous)) throw new ReadFailure("stale_snapshot");
        WriteBook(stamp,"selections",existing.Version,checked(existing.Version+1),proof.Operation,Tx.Encode(next),ct,approval:edit);
    }

    public void SaveLink(CatalogStamp stamp,long version,string document,AssetReference peer,ApprovedEdit edit,CancellationToken ct)
    {
        var receipt=edit.Receipt;
        if (receipt.Action!="link_assets" || receipt.Target.LibraryId!=stamp.LibraryId || peer.LibraryId!=stamp.LibraryId ||
            peer==receipt.Target || receipt.Version!=version+1) throw new ReadFailure("operation_mismatch");
        WriteBook(stamp,"relations",version,checked(version+1),receipt.Operation,document,ct,8<<20,edit,peer);
    }

    public void SaveApproved(CatalogStamp expected,MetadataBook next,ApprovedEdit edit,CancellationToken ct)
    {
        var receipt=edit.Receipt;
        if (next.LibraryId!=expected.LibraryId || next.LastOperation!=receipt.Operation ||
            next.Version!=receipt.Version || receipt.Target.LibraryId!=expected.LibraryId)
            throw new ReadFailure("operation_mismatch");
        WriteBook(expected,"metadata",next.Version-1,next.Version,next.LastOperation,Tx.Encode(next),ct,approval:edit);
    }

    public Task SaveCollectionsAsync(CatalogStamp scope,long expectedVersion,CollectionBook next,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (scope.LibraryId!=next.LibraryId) throw new ReadFailure("not_available");
        WriteBook(scope,"collections",expectedVersion,next.Version,next.LastOperation,Tx.Encode(next),ct);
        return Task.CompletedTask;
    }

    long WriteBook(CatalogStamp stamp,string table,long previous,long next,string operation,string body,
        CancellationToken ct,int budget=Max,ApprovedEdit? approval=null,AssetReference? peer=null)
    {
        var digest=Tx.Digest(new {stamp.LibraryId,previous,body});
        var batch=table=="metadata"?MetadataRows.Prepare(db,stamp,previous,body,ct):null;
        return db.Write(tx=>
        {
            ct.ThrowIfCancellationRequested();
            tx.Require(stamp);
            if (approval!=null)
            {
                approval.Check(stamp);
                var r=approval.Receipt;
                tx.Visible(r.Target,cachedMetadata:peer==null);
                if (peer is {} other) tx.Visible(other);
                var key=ReceiptKey(stamp.LibraryId,r.Principal.Id,r.Scope,r.Action,r.Request);
                if (tx.Receipt(key,ApprovedKind,null)!=null) throw new ReadFailure("operation_mismatch");
                tx.Record(key,ApprovedKind,Tx.Digest(r),Tx.Encode(r));
            }
            if (tx.Receipt(operation,table,digest) is {} result)
            {
                if (approval!=null) throw new ReadFailure("operation_mismatch");
                return long.Parse(result);
            }
            bool refresh=table is "products" or "vocabulary";
            if (table=="relations")
            {
                var before=Read(tx,table,8<<20).Data??"{}";
                refresh=tx.Number("""
                    SELECT coalesce(json_extract($p0,'$.Decisions'),'[]') <> coalesce(json_extract($p1,'$.Decisions'),'[]')
                    """,before,body)!=0;
            }
            if(table=="metadata")
                refresh=MetadataRows.Write(tx,batch,previous,ct);
            else Save(tx,table,previous,next,body,budget);
            tx.Record(operation,table,digest,next.ToString());
            tx.Emit(refresh?"catalog":table=="selections"?"selection":table,operation,catalog:refresh);
            ct.ThrowIfCancellationRequested();
            approval?.Check(stamp);
            return next;
        });
    }

    public (long Version,string? Body) Relations(CatalogStamp stamp) => db.Read(tx=>
    {
        tx.Require(stamp);
        return Read(tx,"relations",8*1024*1024);
    });

    public long SaveRelations(CatalogStamp stamp,long version,string operation,string body,CancellationToken ct) =>
        WriteBook(stamp,"relations",version,checked(version+1),operation,body,ct,8*1024*1024);

    public Rights? For(AssetReference reference) => db.Read(tx=>
    {
        tx.Visible(reference);
        return RightsFor(tx,reference);
    });

    static Rights? RightsFor(Tx tx,AssetReference reference) =>
        tx.Text("SELECT body FROM provenance WHERE asset=$p0 AND rev=$p1",reference.AssetId,reference.Revision) is {} text ?
            Tx.Decode<Rights>(text) : null;

    public void SaveRights(CatalogStamp stamp,Rights value,Rights? expected,string operation) => db.Write(tx=>
    {
        tx.Require(stamp);
        tx.Visible(value.Asset);
        var digest=Tx.Digest(new {value,expected});
        if (tx.Receipt(operation,"rights",digest)!=null) return 0;
        if (RightsFor(tx,value.Asset)!=expected) throw new ReadFailure("stale_snapshot");
        if (new[]{value.Usage,value.Processing,value.Redistribution}.Any(x=>x is not ("yes" or "no" or "unknown")) ||
            new[]{value.Author,value.Source,value.License,value.Evidence}.Any(x=>x.Length>1024) ||
            (value.Usage=="yes" || value.Processing=="yes" || value.Redistribution=="yes") &&
            (string.IsNullOrWhiteSpace(value.License) || string.IsNullOrWhiteSpace(value.Evidence)))
            throw new ReadFailure("invalid_rights");
        tx.Exec("INSERT OR REPLACE INTO provenance VALUES($p0,$p1,$p2)",value.Asset.AssetId,value.Asset.Revision,Tx.Encode(value));
        tx.Emit("scope",value.Asset.AssetId,scope:true);
        tx.Record(operation,"rights",digest,"ok");
        return 0;
    });
}
