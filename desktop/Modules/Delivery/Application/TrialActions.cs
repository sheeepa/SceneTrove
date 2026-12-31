using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Contracts;
using static SceneTrove.Modules.Delivery.Domain.ProjectMapping;

namespace SceneTrove.Modules.Delivery.Application;

public static class TrialActions
{
    static ReadFailure Invalid()=>new("operation_mismatch");
    public static TrialItem[] Prepare(DeliveryReview review)
    {
        var inputs=review.Parts.ToDictionary(p=>p.Source.SourceKey);
        // Include a dependency only if at least one eligible object still needs it.
        var reachable=new HashSet<string>();
        var queue=new Stack<string>(review.Parts.Where(p=>p.Source.Purpose=="object" && p.Action!="blocked")
            .Select(p=>p.Source.SourceKey));
        while(queue.TryPop(out var path))
        {
            if(!reachable.Add(path))continue;
            foreach(var child in inputs[path].Source.Needs)queue.Push(child);
        }
        var order=review.Parts.OrderBy(p=>p.Source.Purpose=="object"?1:0).ToArray();
        var positions=order.Select((p,i)=>(p.Source.SourceKey,i)).ToDictionary(x=>x.SourceKey,x=>x.i);
        return order.Select((p,i)=>
        {
            string action=p.Action;
            if(!reachable.Contains(p.Source.SourceKey))action="blocked";
            return new TrialItem(i,p.Source.Item,p.Mapping,p.DependencyDigest,p.Source.Permission,p.Source.Purpose,
                p.Source.Digest,action,action=="blocked"?"blocked":"planned",
                action=="blocked" && p.Blockers.Length==0?["no_ready_owner"]:p.Blockers,
                Needs:p.Source.Needs.Where(positions.ContainsKey).Select(path=>positions[path]).ToArray());
        }).ToArray();
    }

    public static bool Exact(ProjectObject target,string project,TrialItem source)=>
        project==target.Project && Same(target.Mapping,source.Mapping) && target.State=="saved" && !target.Modified &&
        source.Purpose==target.Purpose && source.Digest==target.Digest &&
        source.Fingerprint==target.Dependencies && source.Permission==target.Permission;

    public static TrialItem[] Undo(TrialOperation old,TrialState current)
    {
        if(old.Kind!="send" || old.Project!=current.Target.Project || old.State is "running" or "unknown")throw Invalid();
        var actual=current.Objects.ToDictionary(x=>x.Mapping,StringComparer.OrdinalIgnoreCase);
        var actions=old.Items.Select(item=>
        {
            string? issue=item.State!="created"?"not_created":
                !actual.TryGetValue(item.Mapping,out var obj)?"not_found":
                obj.Owner!=old.Id || !Exact(obj,old.Project,item)?"target_changed":
                obj.Referenced?"in_use":null;
            return item with {Action=issue==null?"remove":"keep",State=issue==null?"planned":"kept",
                Issues=issue==null?[]:[issue],CreatedBy=old.Id};
        }).ToArray();
        // A kept object can still refer to a previously created texture or material.
        var protect=new Queue<TrialItem>(actions.Where(i=>i.Action=="keep" && old.Items[i.Id].State is "created" or "reused"));
        while(protect.TryDequeue(out var parent))
        {
            foreach(int needed in parent.Needs??[])
            {
                if(needed<0 || needed>=actions.Length)throw Invalid();
                var row=actions[needed];
                if(row.Action!="remove")continue;
                actions[needed]=row with {Action="keep",State="kept",Issues=["retained_dependency"]};
                protect.Enqueue(actions[needed]);
            }
        }
        return actions;
    }

    public static (ProjectObject[] Objects,string State) Receive(TrialOperation op,TrialItem item,TrialState target)
    {
        if(target.Target.Project!=op.Project || target.Pending!=op.Id || item.State!="sent")throw Invalid();
        var actual=target.Objects.ToDictionary(p=>p.Mapping,StringComparer.OrdinalIgnoreCase);
        var current=actual.GetValueOrDefault(item.Mapping);
        if(item.Action=="create" && current==null)
        {
            actual.Add(item.Mapping,new(item.Mapping,op.Project,item.Purpose,item.Digest,item.Fingerprint,
                item.Permission,op.Id,"saved",false,false));
            return (actual.Values.ToArray(),"created");
        }
        if(current!=null && Exact(current,op.Project,item))
        {
            if(item.Action=="reuse")
            {
                actual[item.Mapping]=current with {Referenced=true};
                return (actual.Values.ToArray(),"reused");
            }
            if(item.Action=="remove" && current.Owner==item.CreatedBy && !current.Referenced)
            {
                actual.Remove(item.Mapping);
                return (actual.Values.ToArray(),"removed");
            }
        }
        return (target.Objects,item.Action=="remove"?"kept":"blocked");
    }

    public static bool Agrees(TrialOperation op,TrialItem item,TrialState state,string receipt)
    {
        if(state.Pending!=op.Id || state.Target.Project!=op.Project || item.State!="sent")return false;
        var objects=state.Objects.Where(o=>Same(o.Mapping,item.Mapping)).ToArray();
        return receipt switch
        {
            "created"=>item.Action=="create" && objects is [var added] && added.Owner==op.Id &&
                Exact(added,op.Project,item),
            "reused"=>item.Action=="reuse" && objects is [var existing] && existing.Referenced &&
                Exact(existing,op.Project,item),
            "removed"=>item.Action=="remove" && objects.Length==0,
            "kept"=>item.Action=="remove",
            "blocked"=>item.Action is "create" or "reuse",
            _=>false
        };
    }

    public static string Summary(TrialItem[] rows)
    {
        if(rows.Any(r=>r.State=="sent"))return "unknown";
        bool done=rows.Any(r=>r.State is "created" or "reused" or "removed");
        bool other=rows.Any(r=>r.State is "blocked" or "kept" or "cancelled" or "planned");
        return other?(done?"partial":"stopped"):"complete";
    }
}
