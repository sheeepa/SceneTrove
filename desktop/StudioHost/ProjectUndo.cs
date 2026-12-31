using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Application;
using SceneTrove.Modules.Delivery.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class ProjectDelivery
{
    sealed record Inverse(string Ticket,ProjectTarget Target,string Operation,TrialItem[] Items,long Generation,
        ProjectScope Source,long Until);
    readonly Dictionary<string,Inverse> undos=[];

    async Task<ProjectScope> RevisitAsync(TrialOperation old,CancellationToken ct)
    {
        if(old.Items.Any(i=>i.Source.LibraryId!=owner.LibraryId))throw Unavailable();
        var picks=old.Items.Where(i=>i.Purpose=="object").Select(i=>i.Source).ToArray();
        var source=await inputs.ReadAsync(picks,false,ct);
        var current=source.Inputs.ToDictionary(f=>f.Item);
        if(old.Items.Any(r=>r.State=="created" && (!current.TryGetValue(r.Source,out var now) ||
            r.Permission!=now.Permission || r.Digest!=now.Digest || now.Blockers.Length!=0)))throw Stale();
        return source;
    }

    public Task<TrialUndo> PreviewUndoAsync(string session,string operation,CancellationToken ct)=>Task.Run(async()=>
    {
        await prepare.WaitAsync(ct);
        try
        {
            var current=Current(session);
            var old=Ledger.Lookup(operation)??throw Unavailable();
            if(old.Project!=current.Project)throw Unavailable();
            var source=await RevisitAsync(old,ct);
            var target=Ledger.Read(current.Project);
            if(target.Pending!=null)throw new ReadFailure("reconcile_required");
            var candidates=TrialActions.Undo(old,target);
            int remove=candidates.Count(i=>i.Action=="remove");
            var request=new Inverse(Token(),current,operation,candidates,target.Target.Generation,source,
                Environment.TickCount64+300000);
            lock(sync)
            {
                if(Current(session)!=current)throw Stale();
                foreach(var key in undos.Where(u=>u.Value.Until<=Environment.TickCount64).Select(u=>u.Key).ToArray())
                    undos.Remove(key);
                if(undos.Count>=16)throw new ReadFailure("busy");
                undos.Add(request.Ticket,request);
            }
            return new TrialUndo(request.Ticket,operation,remove,candidates.Length-remove,
                candidates.SelectMany(i=>i.Issues).Distinct().ToArray());
        }
        finally {prepare.Release();}
    },ct);

    public Task<TrialReport> UndoAsync(string ticket,CancellationToken ct)=>Task.Run(async()=>
    {
        await prepare.WaitAsync(ct);
        try
        {
            Inverse undo;
            lock(sync)undo=undos.GetValueOrDefault(ticket)??throw Unavailable();
            if(undo.Until<=Environment.TickCount64 || Current(undo.Target.Session)!=undo.Target)throw Stale();
            if(!undo.Items.Any(i=>i.Action=="remove"))throw new ReadFailure("nothing_to_undo");
            using var exclusive=TrialStorage.Take(undo.Target.Project);
            var old=Ledger.Lookup(undo.Operation)??throw Unavailable();
            var current=await RevisitAsync(old,ct);
            if(Digest(current)!=Digest(undo.Source))throw Stale();
            if(Ledger.Lookup(ticket) is {} earlier)
            {
                if(earlier.Kind!="undo" || earlier.Prior!=old.Id)throw new ReadFailure("operation_mismatch");
                return Report(earlier,ct);
            }
            var actual=Ledger.Read(undo.Target.Project);
            var items=TrialActions.Undo(old,actual);
            if(actual.Target.Generation!=undo.Generation || Digest(items)!=Digest(undo.Items))throw Stale();
            var start=Ledger.Begin(new(ticket,undo.Target.Project,"desktop",Digest(new {old.Id,undo.Target.Project}),
                Digest(undo.Items),"undo",old.Id,"running",items,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),undo.Generation);
            var result=await DispatchAsync(start,item=>
            {
                if(undo.Until<=Environment.TickCount64 || Current(undo.Target.Session)!=undo.Target)throw Stale();
                return inputs.VerifyOriginalAsync(item,current.Stamp,ct);
            },ct);
            return Report(result,ct);
        }
        finally {prepare.Release();}
    },ct);
}
