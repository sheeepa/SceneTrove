using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Selection.Contracts;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class ApplicationBasket
{
    static string Snapshot(CatalogStamp stamp,long version,string[] closed,string[] grants)=>
        Hash(new {stamp,version,closed,grants});

    internal BasketView View(CatalogStamp stamp,Dictionary<AssetReference,BasketEntry> visible,string[] closed,
        string[] grants,Action guard)
    {
        var state=store.State();
        BasketEntry[] Project(IEnumerable<AssetReference> source)=>source.Where(visible.ContainsKey)
            .Select(a=>visible[a]).ToArray();
        var saved=session.Selections.Get().Scenes.Where(c=>c.Collection)
            .Select(c=>new SavedSelection(c.Id,c.Name,Project(c.Choices.Where(x=>x.Asset.HasValue).Select(x=>x.Asset!.Value))))
            .Where(c=>c.Members.Length!=0).ToArray();
        var result=new BasketView(Snapshot(stamp,state.Version,closed,grants),stamp.LibraryId,Project(state.Items),saved,closed);
        guard();
        return result;
    }

    void Save(CatalogStamp stamp,string title,AssetReference[] choices,string operation,string input,Action guard,
        ApprovedEdit? approved=null,CancellationToken ct=default)
    {
        var records=session.Selections.Get();
        if (records.Scenes.Any(s=>s.Id==operation)) throw new ReadFailure("operation_mismatch");
        var entries=choices.Select(a=>new SelectionEntry(Guid.NewGuid().ToString("N"),a,true,"")).ToArray();
        var saved=new SceneRecord(operation,title,"",1,entries,Collection:true);
        var next=records with {Scenes=[..records.Scenes,saved]};
        guard();
        // Only the chosen home commits. Durable rows have no foreign names, paths or access tokens.
        if(approved==null) session.Selections.Save(stamp,records,next,1,[],operation,input);
        else session.Documents.SaveCollectionSelection(stamp,records,next,approved,ct);
    }

    internal BasketResultView Run(CatalogStamp stamp,Dictionary<AssetReference,BasketEntry> visible,string[] closed,
        string[] grants,BasketCommand command,string operation,Action guard)
    {
        string? title=command.Title?.Trim().Normalize();
        bool save=command.Action=="save";
        if (!Key(operation) || command.Action is not ("add" or "remove" or "clear" or "save") ||
            (save ? title is not {Length:>0 and <=128} || title.Any(char.IsControl) : title!=null) ||
            command.Members.Distinct().Count()!=command.Members.Length)
            throw new ReadFailure("invalid_input");
        if (command.Members.Any(a=>!visible.ContainsKey(a))) throw new ReadFailure("not_available");
        var input=Hash(command);
        var who=new BasketOperation(stamp.LibraryId,"desktop","","combined",operation,input,operation);
        var basket=store.Find(who);
        var collection=session.Selections.Find(operation,input);
        if (basket!=null && save || collection!=null && !save) throw new ReadFailure("operation_mismatch");
        guard();
        if (basket!=null || collection!=null) return new(operation,command.Action,command.Members.Length);
        var before=store.State();
        if (command.Snapshot!=Snapshot(stamp,before.Version,closed,grants)) throw new ReadFailure("stale_snapshot");
        var local=before.Items.Where(visible.ContainsKey).ToArray();
        var subset=command.Members.ToHashSet();
        if(command.Action=="clear" && !subset.SetEquals(local)) throw new ReadFailure("stale_snapshot");
        if(save)
        {
            if (!subset.IsSubsetOf(local)) throw new ReadFailure("stale_snapshot");
            Save(stamp,title!,command.Members,operation,input,guard);
        }
        else
        {
            bool insert=command.Action=="add";
            BasketDelta[] delta=insert ? command.Members.Select((a,i)=>new BasketDelta(a,local.Length+i)).ToArray() :
                local.Select((a,i)=>new BasketDelta(a,i)).Where(d=>subset.Contains(d.Asset)).ToArray();
            if (delta.Length!=command.Members.Length) throw new ReadFailure("stale_snapshot");
            var next=Adjust(before,visible.Keys.ToHashSet(),delta,insert);
            store.Apply(who,before,next,insert,delta,guard);
        }
        return new(operation,command.Action,command.Members.Length);
    }
}
