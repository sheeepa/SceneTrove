using static SceneTrove.ApplicationContracts.StudioOutput;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.UseCases;

public sealed partial class StudioExecutor
{
    async Task<ReadReply> ManageAsync(StudioRequest w,CancellationToken ct)
    {
        var o=w.Options;
        var jobs=services.Jobs;
        var models=services.Models;
        switch(w.Action.Key)
        {
            case "models":
                var status=await (models??throw Denied()).StatusAsync(ct);
                return Data(new {status.Running,status.Components,profiles=status.Profiles.Select(p=>new {p.Id,p.Name,p.Revision}),
                    active=status.Active?.ProfileId,documents=status.Active?.Documents,rollback=status.Previous!=null});
            case "history":
                return Page((await (services.Transfer??throw Denied()).HistoryAsync(ct))
                    .Select(x=>new {id=Token("transfer",x.Operation),step=Safe(x.Step),x.Files,x.Bytes,x.Intake}),o);
            case "vocabulary":
                return Page((await (services.Sheets??throw Denied()).VocabularyAsync(ct)).Terms
                    .Select(x=>new {term=x.Path,x.Category,x.Color,x.Aliases,x.Count}),o);
            case "projects":
                var projects=services.Projects??throw Denied();
                return Data(new {current=projects.Targets().Select(t=>new {id=Token("project",t.Session),t.Host,t.Version}),
                    saved=projects.SavedTargets().Select(t=>new {t.Host,t.Version})});
            case "project_history":
                var session=Key("project",o.Id);
                if(services.Projects==null || !services.Projects.Targets().Any(t=>t.Session==session))throw Denied();
                return Page((await services.Projects.HistoryAsync(session,ct)).Select(r=>new
                    {r.State,r.Added,r.Reused,r.Removed,r.Pending,r.Retained,r.Simulated,r.Kind}),o);
            case "repair_history":
                return Page((await (services.Relations??throw Denied()).RepairHistoryAsync(ct))
                    .Select(x=>new {id=Token("repair",x.Operation),x.State,x.Verified,files=x.Files.Length}),o);
            case "graph":case "versions":case "peers":case "replacement":
                return await RelationsAsync(w,ct);
            case "release_models":
                await (models as IModelResidency??throw Denied()).ReleaseIdleAsync(ct);
                break;
            case "analyze":
                var org=services.Organization??throw Denied();
                var current=await org.ReadAsync(w.Items,ct);
                await w.Check(ct);
                await org.AnalyzeAsync(models??throw Denied(),w.Items,current.Version,w.Operation,ct);
                break;
            case "index_policy":
                if(!(await (models??throw Denied()).StatusAsync(ct)).Profiles.Any(p=>p.Id==o.Id))throw Invalid();
                await w.Check(ct);
                await (jobs??throw Denied()).ConfigureAsync(new(o.Enabled??throw Invalid(),o.Id!,o.Captions??false),ct);
                break;
            case "index_control":
                if(jobs==null || o.Name is not ("pause" or "resume" or "cancel" or "rebuild"))throw Invalid();
                var expected=await jobs.InspectAsync(ct);
                await w.Check(ct);
                await jobs.ControlAsync(o.Name,expected,ct);
                break;
            default:throw Invalid();
        }
        return Done();
    }

    async Task<ReadReply> RelationsAsync(StudioRequest w,CancellationToken ct)
    {
        var rel=services.Relations??throw Denied();
        var item=w.Items[0];
        var options=w.Options;
        if(w.Action.Key=="replacement")
        {
            var diff=await rel.CompareAsync(item,w.Items[1],ct);
            return Data(new {diff.Relationship,changes=diff.Changes.Select(c=>new {c.Field,c.State}),
                consumers=diff.Consumers.Count(n=>w.Packs.Any(p=>p.PackId==n.PackId))});
        }
        if(w.Action.Key=="peers")
        {
            var found=await rel.FindPeersAsync(item,options.Text??"",ct);
            var peers=new List<object>();
            foreach(var x in found.Where(x=>w.Packs.Any(p=>p.PackId==x.File.PackId)).Skip(options.Offset??0).Take(24))
                peers.Add(new {member=await w.Expose(x.File.Asset,ct),name=Safe(x.File.Name),x.SameInputs,x.Link,x.Preferred,x.Declined});
            return Data(new {items=peers});
        }
        var graph=await rel.GraphAsync(item,ct);
        if(w.Action.Key=="versions")return Page(graph.History.Select(x=>new {x.Current,x.Format,x.Bytes,x.SameMain,x.SameInputs}),options);
        var nodes=graph.Nodes.Where(n=>w.Packs.Any(p=>p.PackId==n.PackId)).Select(n=>n.Asset).ToHashSet();
        var edges=new List<object>();
        foreach(var edge in graph.Edges.Where(e=>nodes.Contains(e.From) && (e.To==null || nodes.Contains(e.To.Value)))
            .Skip(options.Offset??0).Take(24))
            edges.Add(new {from=await w.Expose(edge.From,ct),to=edge.To is {} target?await w.Expose(target,ct):null,
                edge.State,edge.Role,edge.Cycle});
        return Data(new {items=edges,graph.Truncated});
    }
}
