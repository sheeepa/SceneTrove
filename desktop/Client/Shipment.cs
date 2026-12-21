using Shijing.Contracts;
namespace Shijing.Client;

public sealed partial class CoreHost : IShipment
{
    public Task<Rehearsal> RehearseAsync(ImportPlan plan,string operation,CancellationToken ct)=>
        Client.RehearseAsync(plan,operation,ct);
    public Task<EngineResult> VerifyAsync(Rehearsal test,EditorPair peer,CancellationToken ct)=>
        Client.VerifyAsync(test,peer,ct);
    public Task<ImportPlan> PlanAsync(string targetId,string sceneId,string revision,CancellationToken ct)=>
        Client.PlanAsync(targetId,sceneId,revision,ct);
}
public sealed partial class CoreClient : IShipment
{
    public Task<Rehearsal> RehearseAsync(ImportPlan plan,string operation,CancellationToken ct)=>
        Send<Rehearsal>("projects/rehearse",ct,_=>new{plan=new{plan.SceneId,plan.TargetId,revision=plan.PlanRev},plan.Seal,confirmed=true},operation);
    public Task<EngineResult> VerifyAsync(Rehearsal test,EditorPair peer,CancellationToken ct)=>
        Send<EngineResult>("projects/verify",ct,_=>new{test.TargetId,peer.Handle,test.Seal});
    public Task<ImportPlan> PlanAsync(string targetId,string sceneId,string revision,CancellationToken ct)=>
        Send<ImportPlan>("projects/plan",ct,_=>new{targetId,sceneId,revision});
}
