using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Storage;

public sealed partial class CatalogStore
{
    const string PreparedKind = "host-exchange-v1", UsageKind = "host-usage-v1";
    sealed record Issued(string Manifest,AssetReference[] Items,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Host=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Project=null);
    sealed record Entry(AssetReference Asset,string Operation,string Payload);

    public void IssuedArchive(CatalogStamp stamp,string operation,string manifest,AssetReference[] assets,string? host=null,string? project=null)
        => database.Write(tx=>
        {
            tx.Require(stamp);
            foreach(var asset in assets)tx.Visible(asset);
            if((host==null)!=(project==null))throw new ReadFailure("invalid_input");
            var issued=new Issued(manifest,assets,host,project);
            string seal=Tx.Digest(issued);
            if(tx.Receipt(operation,PreparedKind,seal)==null)
            {
                tx.Record(operation,PreparedKind,seal,Tx.Encode(issued));
                tx.Emit("delivery",operation);
            }
            return true;
        });

    static void Check(Tx tx,CatalogStamp stamp,string operation,string manifest,AssetReference[] assets,string? host=null,string? project=null)
    {
        tx.Require(stamp);
        var issued=Tx.Decode<Issued>(tx.Receipt(operation,PreparedKind,null)??throw new ReadFailure("not_available"));
        if(issued.Manifest!=manifest || assets.Length!=issued.Items.Length ||
            issued.Project!=null && project!=null && issued.Project!=project ||
            issued.Host!=null && host!=null && issued.Host!=host ||
            !assets.ToHashSet().SetEquals(issued.Items))throw new ReadFailure("operation_mismatch");
        foreach(var asset in assets)tx.Visible(asset);
    }

    public void RequireArchive(CatalogStamp stamp,string operation,string manifest,AssetReference[] assets,string? host=null,string? project=null) =>
        database.Read(tx=>{Check(tx,stamp,operation,manifest,assets,host,project);return 0;});

    public void SaveHostUsage(CatalogStamp stamp,string operation,string manifest,string project,
        Dictionary<AssetReference,string> rows)=>database.Write(tx=>
    {
        Check(tx,stamp,operation,manifest,rows.Keys.ToArray(),project:project);
        bool changed=false;
        foreach(var (asset,payload) in rows)
        {
            var entry=new Entry(asset,operation,payload);
            string id=Tx.Digest(new {asset,operation,project,UsageKind})[..32].ToLowerInvariant();
            string scope=Tx.Digest(asset);
            string? old=tx.Receipt(id,UsageKind,scope);
            if(old==null)
            {
                tx.Record(id,UsageKind,scope,Tx.Encode(entry));
                changed=true;
            }
            else if(old!=Tx.Encode(entry))throw new ReadFailure("operation_mismatch");
        }
        if(changed)tx.Emit("delivery",operation);
        return changed;
    });

    public string[] HostUsage(CatalogStamp stamp,AssetReference asset)=>database.Read(tx=>
    {
        tx.Require(stamp);
        tx.Visible(asset,true);
        return tx.All("SELECT result FROM operations WHERE kind=$p0 AND digest=$p1 ORDER BY rowid DESC LIMIT 24",
            row=>Tx.Decode<Entry>(row.GetString(0)),UsageKind,Tx.Digest(asset))
            .Where(r=>r.Asset==asset).Select(r=>r.Payload).ToArray();
    });
}
