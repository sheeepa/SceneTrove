using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Application;
using SceneTrove.Modules.Delivery.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class ProjectDelivery
{
    TrialStorage? storage;
    readonly HashSet<string> approved=[];
    internal ITrialLedger Ledger
    {
        get
        {
            lock(sync)
            {
                if(closed || owner.ApplicationHome==null)throw Unavailable();
                return (storage??=new TrialStorage(owner.ApplicationHome,owner.Home)).Ledger;
            }
        }
    }
    public TargetDescription[] SavedTargets()
    {
        lock(sync)
        {
            var connected=targets.Values.Select(p=>p.Project).ToHashSet();
            return Ledger.Known().Where(t=>!connected.Contains(t.Project)).Select(Describe).ToArray();
        }
    }
    public TargetDescription Reconnect(string id)
    {
        lock(sync)
        {
            if(targets.Count>=16 || targets.Values.Any(t=>t.Project==id))throw Unavailable();
            var saved=Ledger.Read(id).Target;
            if(!saved.Simulated || saved.Session!="")throw Unavailable();
            var target=saved with {Session=Token()};
            targets.Add(target.Session,target);
            return Describe(target);
        }
    }

    public void ApproveSimulation(string ticket,string client)
    {
        lock(sync)
        {
            var plan=Pending(ticket);
            if(string.IsNullOrEmpty(client) || plan.Client!=client || !plan.Target.Simulated ||
               plan.Result.Created+plan.Result.Reused==0)throw Unavailable();
            approved.Add(ticket);
        }
    }

    TrialReport Report(TrialOperation op,CancellationToken ct)
    {
        var current=scope.Browsable(ct);
        var visible=current.Packs.Where(p=>!p.Hidden && !p.Paused).Select(p=>p.Id).ToHashSet();
        var valid=current.Assets.Where(a=>visible.Contains(a.PackId)).Select(a=>a.Reference(owner.LibraryId)).ToHashSet();
        var items=op.Items.Where(i=>valid.Contains(i.Source)).ToArray();
        if(items.Length==0)throw Unavailable();
        int Count(string state)=>items.Count(i=>i.State==state);
        string status=items.Length==op.Items.Length?op.State:TrialActions.Summary(items);
        return new(op.Id,op.Project,status,Count("created"),Count("reused"),Count("removed"),
            Count("sent"),Count("blocked")+Count("kept")+Count("cancelled"),true,op.Kind,op.Prior);
    }

    public Task<TrialReport[]> HistoryAsync(string session,CancellationToken ct)=>Task.Run(()=>
    {
        var target=Current(session);
        var list=new List<TrialReport>();
        foreach(var op in Ledger.History(target.Project,owner.LibraryId))
        {
            try {list.Add(Report(op,ct));}
            catch(ReadFailure e) when(e.Code=="not_available"){}
        }
        if(Current(session).Project!=target.Project)throw Stale();
        return list.ToArray();
    },ct);

    public Task<TrialReport> SimulateAsync(string ticket,CancellationToken ct)=>RunAsync(ticket,null,ct);

    Task<TrialReport> RunAsync(string ticket,string? client,CancellationToken ct)=>Task.Run(async()=>
    {
        await prepare.WaitAsync(ct);
        try
        {
            var plan=Pending(ticket);
            if(plan.Client!=client || !plan.Target.Simulated || !plan.Target.Compatible)throw Unavailable();
            var current=await inputs.ReadAsync(plan.Picks,plan.Whole,ct);
            if(Digest(current)!=Digest(plan.Inputs))throw Stale();
            var items=TrialActions.Prepare(plan.Result);
            if(!items.Any(i=>i.State=="planned"))throw new ReadFailure("not_ready");
            string actor=client==null?"desktop":"delegated";
            var intent=new TrialOperation(ticket,plan.Target.Project,actor,Digest(new {plan.Picks,plan.Whole}),
                plan.Digest,"send",null,"running",items,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            using var exclusive=TrialStorage.Take(intent.Project);
            if(Pending(ticket)!=plan)throw Stale();
            if(Ledger.Lookup(ticket) is {} existing)
            {
                if(existing.Intent!=intent.Intent || existing.Plan!=intent.Plan || existing.Actor!=intent.Actor ||
                   existing.Project!=intent.Project)throw new ReadFailure("operation_mismatch");
                return Report(existing,ct);
            }
            if(Ledger.Read(intent.Project).Pending!=null)throw new ReadFailure("reconcile_required");
            await RecheckAsync(plan,ct);
            var start=Ledger.Begin(intent,plan.Target.Generation);
            var result=await DispatchAsync(start,async item=>
            {
                if(Pending(ticket)!=plan)throw Stale();
                await inputs.VerifyOriginalAsync(item,current.Stamp,ct);
                if(Pending(ticket)!=plan)throw Stale();
            },ct);
            return Report(result,ct);
        }
        finally {prepare.Release();}
    },ct);

    async Task RecheckAsync(Review plan,CancellationToken ct)
    {
        var target=Ledger.Read(plan.Target.Project);
        if(target.Target.Generation!=plan.Target.Generation)throw Stale();
        var current=await inputs.ReadAsync(plan.Picks,plan.Whole,ct);
        var result=policy.Review(plan.Target,current.Inputs,target.Objects,ct);
        if(Digest(new {source=current,result,wholePack=plan.Whole})!=plan.Digest)throw Stale();
        scope.Verify(plan.Inputs.Stamp,ct);
    }

    async Task<TrialOperation> DispatchAsync(TrialOperation start,Func<TrialItem,Task> validate,CancellationToken ct)
    {
        var ledger=Ledger;
        var todo=start.Items.Where(t=>t.State=="planned");
        if(start.Kind=="undo")todo=todo.Reverse();
        foreach(var item in todo)
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                await validate(item);
                ct.ThrowIfCancellationRequested();
            }
            catch(Exception e) when(e is OperationCanceledException or ReadFailure or SceneTrove.Contracts.CoreError or IOException or UnauthorizedAccessException)
            {
                ledger.Finish(start.Id,TrialActions.Summary);
                throw;
            }
            ledger.Sending(start.Id,item.Id);
            ledger.Receive(start.Id,item.Id,TrialActions.Receive);
            var progress=ledger.Confirm(start.Id,item.Id,TrialActions.Agrees);
            if(progress.Items[item.Id].State is "blocked" or "sent")break;
        }
        return ledger.Finish(start.Id,TrialActions.Summary);
    }

    public Task<TrialReport> ReconcileAsync(string session,string operation,CancellationToken ct)=>Task.Run(async()=>
    {
        await prepare.WaitAsync(ct);
        try
        {
            var target=Current(session);
            using var exclusive=TrialStorage.Take(target.Project);
            var op=Ledger.Lookup(operation)??throw Unavailable();
            if(op.Project!=target.Project)throw Unavailable();
            _=Report(op,ct);
            if(op.State is not ("running" or "unknown"))return Report(op,ct);
            foreach(var item in op.Items.Where(x=>x.State=="sent"))
            {
                ct.ThrowIfCancellationRequested();
                Ledger.Confirm(operation,item.Id,TrialActions.Agrees);
            }
            var state=Ledger.Finish(operation,TrialActions.Summary);
            if(Current(session)!=target)throw Stale();
            return Report(state,ct);
        }
        finally {prepare.Release();}
    },ct);
}
