using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public bool CanVerify => CanUseTargets && connection.Current!.Capabilities.Contains("isolatedObserver");
    public async Task<Rehearsal> PrepareLoadAsync(ImportPlan draft)
    {
        if(!CanVerify || client is not IShipment service || draft.Status!="needsValidation")
            throw new CoreError("CapabilityDenied",TextOf("需要已核验的隔离引擎环境。"));
        var result=await service.RehearseAsync(draft,Guid.NewGuid().ToString("N"),lifetime.Token);
        if(result.TargetId==draft.TargetId || result.Seal!=draft.Seal)
            throw new CoreError("RevisionConflict",TextOf("验证副本与当前计划不符。"));
        return result;
    }
    public async Task<EngineResult> CheckLoadAsync(Rehearsal test)
    {
        if(!CanVerify || client is not IShipment service || client is not ITargets targets)
            throw new CoreError("CapabilityDenied",TextOf("尚未连接本次核验工程。"));
        var current=(await targets.ProjectsAsync(lifetime.Token)).Targets.SingleOrDefault(x=>
            x.Rehearsal && x.TargetId==test.TargetId && x.Identity==test.Identity);
        if(current==null)throw new CoreError("RevisionConflict",TextOf("验证目标已变化。"));
        var pair=await PairEditorAsync(current);
        var result=await service.VerifyAsync(test,pair,lifetime.Token);
        if(result.Seal!=test.Seal || result.Proof.Length!=64)throw new CoreError("Blocked",TextOf("引擎证据不完整。"));
        return result;
    }
    public async Task<ImportPlan> PlanImportAsync(Scene scene,IsolatedTarget target)
    {
        if(!CanUseTargets || client is not IShipment service || target.State!="closed")
            throw new CoreError("CapabilityDenied",TextOf("请先关闭目标工程并刷新登记状态。"));
        var generation=sessionEpoch;
        var wanted=scene.Entries.Where(e=>e.Chosen).Select(e=>e.AssetId).ToArray();
        if(wanted.Length==0 || wanted.Any(x=>x==null))
            throw new CoreError("Blocked",TextOf("保存至少一个可用的确定项后再预查。"));
        var result=await service.PlanAsync(target.TargetId,scene.SceneId,scene.Revision,lifetime.Token);
        if(generation!=sessionEpoch || !Online || result.Seal.Length!=64 || result.PlanId!=result.Seal ||
            result.TargetId!=target.TargetId || result.TargetIdentity!=target.Identity ||
            result.PlanRev!=scene.Revision || result.SceneId!=scene.SceneId || !result.Approved.SequenceEqual(wanted) ||
            Desk?.Scenes.SingleOrDefault(x=>x.SceneId==scene.SceneId)?.Revision!=scene.Revision ||
            Page?.ScopeEpoch!=result.Scope || Page?.CatalogRev!=result.Catalog ||
            result.Status is not ("blocked" or "needsValidation" or "ready") || result.Ledger.Length==0 ||
            result.Files<0 || result.Additions<0 || result.Reused<0)
            throw new CoreError("RevisionConflict",TextOf("预查时方案、来源或工程已发生变化，请重新读取。"));
        return result;
    }
}
