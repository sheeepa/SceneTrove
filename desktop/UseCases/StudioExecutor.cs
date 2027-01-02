using static SceneTrove.ApplicationContracts.StudioOutput;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.UseCases;

// One executor per approved connection. No view, Dispatcher, or global current library.
public sealed partial class StudioExecutor(StudioServices services)
{
    readonly Dictionary<(string Kind,string Key),string> tokens=[];
    (string Token,long Version,AssetReference[] Targets)? undo;
    readonly HashSet<string> created=[];
    string Token(string kind,string key)
    {
        if(tokens.TryGetValue((kind,key),out var id))return id;
        if(tokens.Count>=4096)throw new ReadFailure("over_budget");
        return tokens[(kind,key)]=Guid.NewGuid().ToString("N");
    }
    string Key(string kind,string? id)=>tokens.FirstOrDefault(t=>t.Key.Kind==kind && t.Value==id)
        .Key.Key??throw Denied();

    readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> editorHandles=new();
    IEditorNavigation Navigation=>services.Projects as IEditorNavigation??throw Denied();
    string Editor(string? id)=>id!=null && editorHandles.TryGetValue(id,out var session)?session:throw Denied();

    async Task<ReadReply> NavigateAsync(StudioRequest w,CancellationToken ct)
    {
        if(w.Action.Key=="ue_projects")
        {
            var list=new List<object>();
            foreach(var project in await Navigation.ConnectedAsync(ct))
            {
                var range=await Navigation.ScopeAsync(project.Id,w.Packs,ct);
                if(range.Stamp!=w.Stamp || range.Members.Length==0)continue;
                var token=Token("ue",project.Id);
                editorHandles[token]=project.Id;
                list.Add(new {project_id=token,name=Safe(project.Name),hint=project.Hint,count=range.Members.Length});
            }
            return Data(new {projects=list});
        }
        if(string.IsNullOrEmpty(w.Options.Id))throw Invalid();
        var id=Editor(w.Options.Id);
        if(w.Action.Key=="ue_locate")
        {
            await Navigation.LocateAsync(id,w.Items,w.Packs,w.Check,ct);
            return Data(new {applied=true,selected=w.Items.Length});
        }
        if(w.Action.Key is not ("ue_pack" or "ue_show") || services.Focus==null)throw Denied();
        var selected=await Navigation.ScopeAsync(id,w.Packs,ct);
        if(selected.Stamp!=w.Stamp)throw Denied();
        var match=selected.Members.SingleOrDefault(x=>x.Asset==w.Items.Single())??throw Denied();
        await w.Check(ct);
        Navigation.Check(id);
        await services.Focus(new(id,w.Operation,match.Asset,match.Pack,w.Action.Key=="ue_pack"),ct);
        return Done();
    }

    public StudioAccess Bind(StudioGrant grants)=>new(grants,async (work,ct)=>
    {
        StudioPolicy.Require(grants,work.Action);
        if(services.LibraryId!=work.Stamp.LibraryId)throw Denied();
        await work.Check(ct);
        if(work.Action.Grant==StudioGrant.Manage)
        {
            if(!await services.FullScope(work.Packs,ct))throw Denied();
            await work.Check(ct);
        }
        try
        {
            if(work.Action.Session)return await services.Session(work,ct);
            return work.Action.Grant switch
            {
                StudioGrant.Navigate=>await NavigateAsync(work,ct),
                StudioGrant.Read=>await ReadAsync(work,ct),
                StudioGrant.Edit=>await EditAsync(work,ct),
                StudioGrant.Render=>await ViewAsync(work,ct),
                StudioGrant.Manage=>await ManageAsync(work,ct),
                _=>throw Denied()
            };
        }
        catch(ReadFailure e) when(e.Code is not ("invalid_input" or "stale_snapshot" or "over_budget" or
            "busy" or "model_unavailable" or "no_preview")){throw Denied();}
    },grants.HasFlag(StudioGrant.Navigate)?
        (id,allowed,token)=>Navigation.ScopeAsync(Editor(id),allowed,token):null,
        grants.HasFlag(StudioGrant.Navigate)?id=>Navigation.Check(Editor(id)):null);

    async Task<ReadReply> ReadAsync(StudioRequest w,CancellationToken ct)
    {
        var o=w.Options;
        switch(w.Action.Key)
        {
            case "version":
                return Data((services.Sheets??throw Denied()).Build);
            case "metadata":
                var view=await (services.Organization??throw Denied()).ReadAsync(w.Items,ct);
                return Data(new {items=w.Items.Select(item=>
                {
                    var row=view.Items.Single(n=>n.Asset==item);
                    return new {row.Tags,row.Category,row.Rating,row.Color,title=Safe(row.Title),
                        description=Safe(row.Description),note=Safe(row.Note),row.Aliases,
                        fields=row.Fields.Select(f=>new {f.Name,f.Kind,f.Number,f.Unit,text=Safe(f.Text)}),
                        suggestions=row.Suggestions.Select(s=>new {id=Token("suggestion",s.Input.Id),
                            s.State,title=Safe(s.Input.Title),s.Input.Tags,s.Input.Category})};
                })});
            case "rights":
                var results=new List<object>();
                foreach(var asset in w.Items)
                {
                    var rights=await (services.Rights??throw Denied()).ReadAsync(asset,ct);
                    results.Add(new {known=rights!=null,author=Safe(rights?.Author),license=Safe(rights?.License),
                        usage=Safe(rights?.Usage),processing=Safe(rights?.Processing),redistribution=Safe(rights?.Redistribution)});
                }
                return Data(new {items=results});
            case "filter":
                return await HitsAsync(w,await (services.Organization??throw Denied()).ReviewAsync(w.Items,o.Filter??throw Invalid(),ct),ct);
            case "collections":case "collection":
                var org=services.Organization??throw Denied();
                var book=await org.ReadAsync([],ct);
                var packs=w.Packs.Select(x=>x.PackId).ToHashSet();
                var all=await services.FullScope(w.Packs,ct);
                var visible=book.Collections.Where(c=>c.PackIds is {Length:>0} ids ? ids.All(packs.Contains) :
                    c.PackIds==null && all).ToArray();
                if(w.Action.Key=="collections")
                    return Page(visible.Select(c=>new {id=Token("collection",c.Id),name=Safe(c.Name)}),o);
                var selected=visible.SingleOrDefault(c=>c.Id==Key("collection",o.Id))??throw Denied();
                return await HitsAsync(w,await org.EvaluateAsync(selected,ct),ct);
            default:throw Invalid();
        }
    }

    static async Task<ReadReply> HitsAsync(StudioRequest w,CollectionEvaluation result,CancellationToken ct)
    {
        var rows=new List<object>();
        foreach(var x in result.Rows.Skip(w.Options.Offset??0).Take(25))
            rows.Add(new {member=await w.Expose(x.Asset,ct),name=Safe(x.Name),x.Kind,x.Form,x.Decision,x.Reasons,
                x.WidthMm,x.HeightMm,x.DepthMm,x.Triangles,x.MaterialSlots,x.MissingReferences});
        return Data(new {items=rows.Take(24),next_offset=rows.Count>24?(w.Options.Offset??0)+24:(int?)null});
    }

}
