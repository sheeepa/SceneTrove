using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Application;

namespace SceneTrove.StudioHost;

internal sealed partial class ProjectDelivery
{
    // A simulated object can establish a known source reference only. Never create a new
    // library row, infer a host import or claim a link to live project content from this evidence.
    public Task<ReturnReview> PreviewReturnAsync(string session,string operation,AssetReference[] selected,CancellationToken ct)
    {
        var frozen=selected.ToArray();
        if(frozen.Length>128 || frozen.Distinct().Count()!=frozen.Length)throw new ReadFailure("invalid_input");
        return Task.Run(async()=>
        {
            await prepare.WaitAsync(ct);
            try
            {
                var target=Current(session);
                var old=Ledger.Lookup(operation)??throw Unavailable();
                if(old.Kind!="send" || target.Project!=old.Project || old.State is "unknown" or "running")
                    throw Unavailable();
                var state=Ledger.Read(old.Project);
                if(state.Pending!=null)throw new ReadFailure("reconcile_required");
                var view=scope.Current(ct);
                var visible=view.Packs.Where(p=>!p.Hidden && !p.Paused).Select(p=>p.Id).ToHashSet();
                var known=view.Assets.Where(a=>visible.Contains(a.PackId)).ToDictionary(a=>a.Reference(owner.LibraryId));
                var objects=state.Objects.ToDictionary(x=>x.Mapping,StringComparer.OrdinalIgnoreCase);
                var allowed=old.Items.Where(r=>r.Purpose=="object" && r.State is "created" or "reused" &&
                    known.ContainsKey(r.Source)).ToDictionary(r=>r.Source);
                if(frozen.Length>0 && !frozen.All(allowed.ContainsKey))throw Unavailable();
                var roots=frozen.Length==0?allowed.Keys.ToArray():frozen;
                if(roots.Length==0)throw Unavailable();
                var queue=new Queue<int>(roots.Select(k=>allowed[k].Id));
                var seen=new HashSet<int>();
                var results=new List<ReturnCandidate>();
                while(queue.TryDequeue(out var id))
                {
                    ct.ThrowIfCancellationRequested();
                    if(!seen.Add(id))continue;
                    if(id<0 || id>=old.Items.Length)throw new ReadFailure("invalid_record");
                    var item=old.Items[id];
                    if(!known.TryGetValue(item.Source,out var entry))throw Unavailable();
                    string verdict="known";
                    if(!objects.TryGetValue(item.Mapping,out var obj))verdict="not_found";
                    else if(!TrialActions.Exact(obj,old.Project,item))verdict="target_changed";
                    else
                    {
                        try {await inputs.VerifyOriginalAsync(item,view.Stamp,ct);}
                        catch(ReadFailure){verdict="review_source";}
                    }
                    results.Add(new(item.Source,entry.Name,item.Purpose,verdict,item.Needs?.Length??0));
                    foreach(var child in item.Needs??[])queue.Enqueue(child);
                }
                scope.Verify(view.Stamp,ct);
                if(Current(session)!=target || Ledger.Read(old.Project).Target.Generation!=state.Target.Generation)
                    throw Stale();
                return new ReturnReview(operation,old.Project,results.ToArray(),true);
            }
            finally {prepare.Release();}
        },ct);
    }
}
