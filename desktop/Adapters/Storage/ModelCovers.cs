using System.Security.Cryptography;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Adapters.Storage;

// Cover changes are independent of the source revision. Keep the original preview for a lossless reset.
public sealed class ModelCovers(LibraryDatabase db)
{
    sealed record Decision(AssetReference Item,string? Default,string? Shown,bool Custom);
    const string Kind="model-cover-v1";

    static Decision Current(Tx tx,AssetReference item,string? shown)
    {
        tx.Visible(item);
        var text=tx.Text("SELECT result FROM operations WHERE kind=$p0 AND digest=$p1 ORDER BY rowid DESC LIMIT 1",
            Kind,Tx.Digest(item));
        if (text!=null)
        {
            var value=Tx.Decode<Decision>(text);
            if (value.Item!=item) throw new ReadFailure("invalid_record");
            if (value.Shown==shown) return value;
        }
        return new(item,shown,shown,false);
    }

    internal static bool Retain(Tx tx,AssetReference item,string? shown)=>
        shown!=null && Current(tx,item,shown).Custom;

    public string? SearchInput(AssetReference item,string? shown) =>
        db.Read(tx=>Current(tx,item,shown).Default);

    public bool Changed(AssetReference item,string? shown)=>db.Read(tx=>Current(tx,item,shown).Custom);

    public CatalogStamp Set(CatalogStamp stamp,StoredAsset asset,byte[]? png)=>db.Write(tx=>
    {
        tx.Require(stamp);
        var item=asset.Reference(stamp.LibraryId);
        var prior=Current(tx,item,asset.Thumbnail);
        if (asset.Kind!="model" || png!=null && png.Length is 0 or >8388608)
            throw new ReadFailure("invalid_input");
        string? hash=prior.Default;
        if(png!=null)
        {
            hash=Convert.ToHexString(SHA256.HashData(png));
            tx.Exec("INSERT OR IGNORE INTO previews VALUES($p0,$p1)",hash,png);
        }
        if (hash!=null && (tx.Scalar("SELECT png FROM previews WHERE hash=$p0 AND length(png)<=8388608",hash)
            is not byte[] saved || Convert.ToHexString(SHA256.HashData(saved))!=hash))
            throw new ReadFailure("invalid_preview");
        if (tx.Exec("UPDATE files SET body=$p0 WHERE id=$p1 AND rev=$p2 AND body=$p3 AND live=1",
            Tx.Encode(asset with {Thumbnail=hash}),asset.Id,asset.Revision,Tx.Encode(asset))!=1)
            throw new ReadFailure("stale_snapshot");
        tx.Record(Guid.NewGuid().ToString("N"),Kind,Tx.Digest(item),Tx.Encode(prior with {Shown=hash,Custom=png!=null}));
        tx.Emit("catalog",asset.SourceId,catalog:true);
        return tx.Stamp();
    });
}
