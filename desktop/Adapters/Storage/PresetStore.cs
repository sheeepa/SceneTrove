using SceneTrove.Kernel;
using SceneTrove.Modules.Validation.Contracts;

namespace SceneTrove.Adapters.Storage;

public sealed class PresetStore(LibraryDatabase database)
{
    static PresetRecord? Find(Tx tx,string id) => tx.Text("SELECT body FROM presets WHERE id=$p0",id) is {} data
        ? Tx.Decode<PresetRecord>(data) : null;
    static void Save(Tx tx,PresetRecord value) => tx.Exec("INSERT OR REPLACE INTO presets VALUES($p0,$p1)",value.Id,Tx.Encode(value));
    static string? Default(Tx tx)=>tx.Text("SELECT subject FROM events WHERE topic='preset-default' ORDER BY seq DESC LIMIT 1");
    public string? Default()=>database.Read(Default);
    public PresetRecord[] All() => database.Read(tx=>tx.All("SELECT body FROM presets ORDER BY id",
        r=>Tx.Decode<PresetRecord>(r.GetString(0))));

    public long Configure(string id,long generation,string action,PresetRecord? package,string operation) =>
        database.Write(tx=>
        {
            var digest=Tx.Digest(new {id,generation,action,package});
            if(tx.Receipt(operation,"preset",digest) is {} prior) return long.Parse(prior);
            var previous=Find(tx,id);
            if ((previous?.Generation??0)!=generation) throw new ReadFailure("stale_snapshot");
            if(action is "default" or "unset")
            {
                if(previous==null || !previous.Enabled || action=="unset" && Default(tx)!=id || package!=null)
                    throw new ReadFailure("invalid_input");
                var selected=tx.Emit("preset-default",action=="default"?id:"");
                Save(tx,previous with {Generation=selected});
                tx.Record(operation,"preset",digest,selected.ToString());
                return selected;
            }
            var next=tx.Emit("presets",id);
            if (action=="install" && package!=null && package.Id==id)
            {
                if (previous!=null && (previous.Publisher!=package.Publisher || previous.Version>=package.Version))
                    throw new ReadFailure("incompatible");
                if (previous==null && tx.Number("SELECT count(*) FROM presets")>=32) throw new ReadFailure("over_budget");
                Save(tx,package with {Generation=next,Enabled=false});
            }
            else if (action=="remove" && previous!=null) tx.Exec("DELETE FROM presets WHERE id=$p0",id);
            else if (action is "enable" or "disable" && previous!=null)
                Save(tx,previous with {Enabled=action=="enable",Generation=next,Failures=0});
            else throw new ReadFailure("invalid_input");
            if(action is "remove" or "disable" or "install" && Default(tx)==id)tx.Emit("preset-default","");
            tx.Record(operation,"preset",digest,next.ToString());
            return next;
        });

    public PresetHistory? History(string operation) => database.Read(tx=>
        tx.Text("SELECT data FROM checks WHERE op=$p0",operation) is {} data?Tx.Decode<PresetHistory>(data):null);

    public void Finish(PresetRecord preset,AssetReference asset,CatalogStamp stamp,string operation,string? result) =>
        database.Write(tx=>
        {
            tx.Require(stamp);
            tx.Visible(asset);
            var current=Find(tx,preset.Id);
            if (current==null || !current.Enabled || current.Generation!=preset.Generation)
                throw new ReadFailure("not_available");
            int failures=result==null?current.Failures+1:0;
            Save(tx,current with {Failures=failures,Enabled=failures<3});
            tx.Exec("INSERT INTO checks VALUES($p0,$p1)",operation,Tx.Encode(new PresetHistory(preset.Id,
                asset.AssetId,asset.Revision,operation,preset.Generation,result??"failed")));
            tx.Emit("checks",asset.AssetId);
            return 0;
        });
}
