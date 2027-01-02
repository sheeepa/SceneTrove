using static SceneTrove.ApplicationContracts.StudioOutput;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.UseCases;

public sealed partial class StudioExecutor
{
    async Task<ReadReply> EditAsync(StudioRequest w,CancellationToken ct)
    {
        var o=w.Options;
        if(w.Action.Key is "set_cover" or "reset_cover")
        {
            await using(var model=await (services.Viewer??throw Denied()).OpenAsync(w.Items.Single(),ct))
            {
                await model.ValidateAsync(ct);
                await w.Check(ct);
                await model.SetCoverAsync(w.Action.Key=="reset_cover"?null:Camera(o),ct);
            }
            await services.CoverChanged(ct);
            return Done();
        }
        var org=services.Organization??throw Denied();
        var state=await org.ReadAsync(w.Items,ct);
        switch(w.Action.Key)
        {
            case "save_collection":
                var collection=new SmartCollection(Guid.NewGuid().ToString("N"),Text(o.Name),
                    o.Filter??throw Invalid(),w.Packs.Select(p=>p.PackId).ToArray());
                await w.Check(ct);
                await org.SaveCollectionAsync(collection,state.CollectionVersion,w.Operation,ct);
                created.Add(collection.Id);
                return Data(new {id=Token("collection",collection.Id),applied=true});
            case "delete_collection":
                var id=Key("collection",o.Id);
                if(!created.Contains(id) || !state.Collections.Any(c=>c.Id==id &&
                    c.PackIds is {Length:>0} idsInScope && idsInScope.All(key=>w.Packs.Any(item=>item.PackId==key))))throw Denied();
                await w.Check(ct);
                await org.DeleteCollectionAsync(id,state.CollectionVersion,w.Operation,ct);
                created.Remove(id);
                return Done();
            case "undo_patch":
                if(undo is not {} last || last.Token!=o.Id || last.Version!=state.Version ||
                    !last.Targets.SequenceEqual(w.Items))throw Denied();
                await w.Check(ct);
                await org.UndoAsync(last.Version,w.Operation,ct);
                undo=null;
                return Done();
            case "preview_patch":case "patch":case "suggestion":
                var plan=w.Action.Key=="suggestion"?
                    await org.PreviewDecisionAsync([new(w.Items.Single(),Key("suggestion",o.Id),o.Enabled??throw Invalid())],
                        state.Version,ct):
                    await org.PreviewAsync(w.Items,o.Patch??throw Invalid(),state.Version,ct);
                if(plan.Changes.Any(c=>c.Before.Asset!=c.After.Asset || !w.Items.Contains(c.After.Asset)))throw Denied();
                if(w.Action.Key=="preview_patch")return Data(new {changes=plan.Changes.Select(c=>new
                    {index=Array.IndexOf(w.Items,c.After.Asset),c.After.Tags,c.After.Rating,c.After.Category,
                        title=Safe(c.After.Title),c.After.Color,description=Safe(c.After.Description),note=Safe(c.After.Note)})});
                await w.Check(ct);
                var version=await org.ApplyAsync(plan.Operation,ct);
                undo=(Guid.NewGuid().ToString("N"),version,w.Items);
                return Data(new {applied=true,count=plan.Changes.Length,undo_id=undo.Value.Token});
            default:throw Invalid();
        }
    }
}
