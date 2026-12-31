using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.UseCases;

public sealed partial class AuthorizedReads
{
    sealed record ReviewedWork(CatalogStamp Stamp,IndexWork Work,DateTimeOffset Until,
        string? Action=null,ReadReply? Reply=null);

    readonly Dictionary<string,ReviewedWork> jobViews=[];
    readonly SemaphoreSlim jobAccess=new(1,1);

    async Task<ReadReply> ModelJobsAsync(ReadCall call,CatalogStamp stamp,CancellationToken ct)
    {
        if(tasks==null)throw new ReadFailure("not_available");
        if(call!=new ReadCall("model_jobs",Action:call.Action,PlanId:call.PlanId) ||
            call.Action is not ("status" or "pause" or "resume" or "cancel" or "rebuild" or "release") ||
            (call.Action=="status")!=(call.PlanId==null))throw new ReadFailure("invalid_input");

        await jobAccess.WaitAsync(ct);
        try
        {
            var packs=await catalog.PacksAsync(ct);
            if(packs.ScopeEpoch!=stamp.ScopeEpoch || packs.CatalogRev!=stamp.CatalogRev ||
                !scope.Allowed.SetEquals(packs.Items.Select(i=>i.Key)))throw new ReadFailure("not_available");
            var now=clock.GetUtcNow();
            foreach(var item in jobViews.Where(p=>p.Value.Until<=now).ToArray())jobViews.Remove(item.Key);
            if(call.Action=="status")
            {
                var observed=await tasks.InspectAsync(ct);
                var model=await tasks.ModelsAsync(ct);
                await snapshot.FinishAsync(stamp,ct);
                if(jobViews.Count>=32)jobViews.Remove(jobViews.MinBy(p=>p.Value.Until).Key);
                var id=Guid.NewGuid().ToString("N");
                jobViews.Add(id,new(stamp,observed,now.AddMinutes(2)));
                return Data(new {plan_id=id,state=observed.State,attempts=observed.Attempts,
                    automatic=observed.Settings.Automatic,ready=model.Active?.Current==true,
                    documents=model.Active?.Documents,images=model.Active?.Pictures,
                    progress=observed.Progress==null?null:new {step=observed.Progress.Step,
                        done=observed.Progress.Done,total=observed.Progress.Total}});
            }

            if(!jobViews.TryGetValue(call.PlanId!,out var plan) || plan.Stamp!=stamp)
                throw new ReadFailure("stale_snapshot");
            if(plan.Action!=null)
            {
                if(plan.Action!=call.Action)throw new ReadFailure("operation_mismatch");
                return plan.Reply??throw new ReadFailure("reconcile_required");
            }
            if(call.Action is "rebuild" or "resume")
            {
                var info=await tasks.ModelsAsync(ct);
                if(!info.Profiles.Any(p=>p.Id==plan.Work.Settings.Profile))
                    throw new ReadFailure("model_unavailable");
            }
            await snapshot.FinishAsync(stamp,ct);
            var started=plan with {Action=call.Action};
            jobViews[call.PlanId!]=started;
            await tasks.ControlAsync(call.Action,plan.Work,ct);
            var result=Data(new {plan_id=call.PlanId,action=call.Action,accepted=true});
            jobViews[call.PlanId!]=started with {Reply=result};
            return result;
        }
        finally {jobAccess.Release();}
    }
}
