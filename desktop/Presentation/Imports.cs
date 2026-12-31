using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public bool CanImport => Local && client is IImports && connection.Current!.Capabilities.Contains("isolatedImport");
    IImports Imports => CanImport && client is IImports service ? service:
        throw new CoreError("CapabilityDenied",TextOf("当前版本不支持隔离工程交接。"));
    public static ImportIntent CommitIntent(ImportPlan p)
    {
        if(p.Status!="ready" || p.Files<=0 || p.Issues.Length!=0 || p.Needs.Length!=0 || p.Runtime?.Length!=64)
            throw new CoreError("Blocked",TextOf("请先完成本次预查和必要验证。"));
        if(p.DynamicEntries<0 || p.DynamicEntries>p.Approved.Length || p.CompileWarnings<0 ||
           ((p.CompileWarnings>0 || p.DynamicEntries>0 || p.LoadProof!=null) && p.LoadProof?.Length!=64))
            throw new CoreError("Blocked",TextOf("请核对本次加载证据和编译警告。"));
        return new("commit",p.TargetId,p.SceneId,p.PlanRev,p.Seal,LoadProof:p.LoadProof);
    }
    public async Task<Confirmation> RequestPermission(ImportIntent intent)
    {
        var generation=sessionEpoch;
        var operation=Guid.NewGuid().ToString("N");
        var answer=await Imports.ArmAsync(intent,operation,lifetime.Token);
        if(generation!=sessionEpoch || !Online || answer.Seal!=intent.Seal || answer.Operation!=operation ||
            answer.Ticket.Length!=64 || answer.ExpiresIn is <1 or >900)
            throw new CoreError("RevisionConflict",TextOf("请重新核对目标，再确认本次操作。"));
        return answer;
    }
    public async Task<ImportRecord> ConfirmAsync(ImportIntent intent,Confirmation confirm,Action<ImportProgress> notify)
    {
        var generation=sessionEpoch;
        if(!Online || intent.Seal!=confirm.Seal)throw new CoreError("CapabilityDenied",TextOf("计划已经失效。"));
        var service=Imports;
        var result=service.SubmitAsync(intent,confirm,lifetime.Token);
        try
        {
            while(!result.IsCompleted)
            {
                if(await Task.WhenAny(result,Task.Delay(350,lifetime.Token))==result)break;
                if(!Online || lifetime.IsCancellationRequested || generation!=sessionEpoch)break;
                try
                {
                    var tick=await service.ImportProgressAsync(lifetime.Token);
                    if(!result.IsCompleted && tick.Operation==confirm.Operation && tick.Done<=tick.Total)notify(tick);
                }
                catch(Exception){break;}
            }
            var response=await result;
            if(generation!=sessionEpoch || !Online || response.Operation!=(intent.Original??confirm.Operation) ||
                response.Seal!=intent.Seal || response.TargetId!=intent.TargetId || response.SceneId!=intent.SceneId ||
                response.Revision!=intent.Revision)throw new InvalidDataException();
            return response;
        }
        catch(Exception)
        {
            // The service may have accepted the operation. Only query the original id, never repeat a write.
            throw new CoreError("Review",Phrase($"尚未确认结果。请从导入历史核对操作 {intent.Original??confirm.Operation}，不要重复提交。"));
        }
    }
    public Task<CancelImport> CancelPermission(Confirmation confirm)=>Imports.CancelImportAsync(confirm.Operation,lifetime.Token);
    public async Task<ImportRecord[]> ImportHistoryAsync()
    {
        var generation=sessionEpoch;
        var records=(await Imports.HistoryAsync(lifetime.Token)).Items;
        if(!Online || generation!=sessionEpoch)throw new CoreError("RevisionConflict",TextOf("连接已变化。"));
        return records;
    }
    public Task<ImportRecord> InspectRunAsync(string op)=>Imports.ImportStatusAsync(op,lifetime.Token);
    public sealed record BatchCheck(IsolatedTarget Host,EditorPair Peer,LoadedBatch Proof);
    public async Task<BatchCheck> LoadCommittedAsync(ImportRecord row)
    {
        if(!CanVerify || row.State!="committed" || client is not IBatchObserver observer ||
            row.TargetId==null || row.Items is not {Length:>0})
            throw new CoreError("CapabilityDenied",TextOf("只有已提交的隔离批次可以核对。"));
        var generation=sessionEpoch;
        var host=(await TargetsAsync(false)).Items.SingleOrDefault(x=>
            x.TargetId==row.TargetId && x.State=="editor" && !x.Rehearsal);
        if(host==null)throw new CoreError("Unavailable",TextOf("未检测到此批次的受限编辑器。文件提交状态保留。"));
        var peer=await PairEditorAsync(host);
        var result=await observer.ObserveAsync(row.Operation,peer,lifetime.Token);
        if(!Online || generation!=sessionEpoch || result.Operation!=row.Operation ||
           result.Count<row.Items.Length || result.Proof.Length!=64 || result.Meshes<0 || result.Slots<0 ||
           result.Blueprints<0 || result.Count<result.Meshes+result.Blueprints ||
           result.Components<result.MeshComponents || result.MeshComponents<result.BoundMeshes || result.BoundMeshes<0 ||
           result.GraphTemplates<0 || result.GraphTemplates>result.Components || result.ScriptFunctions<0 ||
           result.CompileWarnings<0 || result.CompileWarnings>result.Blueprints || result.DynamicEntries<0 ||
           result.DynamicEntries>row.Items.Length || result.DynamicEntries>result.Blueprints)
           throw new CoreError("RevisionConflict",TextOf("本次连接或引擎证明已变化，请重新核对。"));
        return new(host,peer,result);
    }
    public async Task<string[]> LocateBatchAsync(ImportRecord row,BatchCheck verified)
    {
        if(!CanVerify || client is not IBatchObserver observer || row.State!="committed" ||
           row.TargetId!=verified.Host.TargetId || row.Operation!=verified.Proof.Operation || row.Items is not {Length:>0})
           throw new CoreError("CapabilityDenied",TextOf("请先核对本批次的引擎加载结果。"));
        var generation=sessionEpoch;
        var peer=await PairEditorAsync(verified.Host,verified.Peer);
        var answer=await observer.LocateAsync(verified.Proof,peer,lifetime.Token);
        var expected=row.Items.Select(p=>p+"."+p[(p.LastIndexOf('/')+1)..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(!Online || generation!=sessionEpoch || answer.Operation!=row.Operation || answer.Proof!=verified.Proof.Proof ||
           answer.Selected.Length!=row.Items.Length || expected.Count!=row.Items.Length || !expected.SetEquals(answer.Selected))
           throw new CoreError("RevisionConflict",TextOf("未核实完整选中集合，文件提交状态保留。"));
        return answer.Selected;
    }
    public static string ImportStatusText(string state)=>state switch{
        "committed"=>TextOf("已写入，尚未核对 UE 定位"),"undone"=>TextOf("已撤回，新增文件已移至保留区"),
        "undoing"=>TextOf("撤回未完成，需核对现场"),"restoring"=>TextOf("补回未完成"),
        "staging"=>TextOf("正在准备副本"),"publishing"=>TextOf("正在写入"),"withdrawing"=>TextOf("正在撤回"),
        "rechecked"=>TextOf("已复核，等待写入"),"prepared"=>TextOf("已准备，尚未完整提交"),"accepted"=>TextOf("已受理，待核对"),"restored"=>TextOf("已补回"),
        _=>TextOf("状态待核对，请保留现场")
    };
}
