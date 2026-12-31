using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public bool CanProduce=>Local && client is IProduction;
    IProduction Studio=>CanProduce?(IProduction)client:throw RegisterChanged();
    public async Task<Asset[]> ProductionSelection(Scene? scene)
    {
        string?[] ids=scene!=null?scene.Entries.Where(i=>i.Chosen).Select(i=>i.AssetId).ToArray():
            Selected.Count>1?Selected.ToArray():Detail?.Item is {} focus?[focus.AssetId]:
            Selected.Count>0?Selected.ToArray():Desk?.Basket??[];
        if(ids.Length>32)throw new CoreError("InvalidInput",TextOf("请先选取不超过 32 件物件。"));
        List<Asset> items=[];
        foreach(var id in ids)
        {
            if(id==null || await ResolveAsync(id) is not {} tile)throw RegisterChanged();
            items.Add(tile.Asset);
        }
        return items.ToArray();
    }
    public async Task<WorkflowSettings> ReadWorkflowsAsync()
    {
        var gen=sessionEpoch;
        var data=await Studio.PoliciesAsync(lifetime.Token);
        if(gen!=sessionEpoch || !Local || data.Items.Length is 0 or >65 || data.Items.Any(i=>i.Policy.Params.Length!=9))
            throw RegisterChanged();
        return data;
    }
    public async Task<WorkflowTemplate> SaveWorkflowAsync(WorkflowTemplate input)
    {
        var gen=sessionEpoch;
        var version=await Studio.SavePolicyAsync(input,lifetime.Token);
        if(gen!=sessionEpoch || !Local)throw RegisterChanged();
        return input with{Revision=version.Revision};
    }
    public async Task<WorkshopAudit> ReviewInputsAsync(WorkshopScope request)
    {
        var gen=sessionEpoch;
        var data=await Studio.AuditAsync(request,lifetime.Token);
        if(gen!=sessionEpoch || request.Stamp!=data.Stamp || request.Preset!=data.Preset || request.Revision!=data.Revision ||
           !data.ReadOnly || !data.Items.Select(r=>(r.Asset.AssetId,r.Asset.Rev)).SequenceEqual(request.Picks.Select(p=>(p.AssetId,p.Revision))))
            throw RegisterChanged();
        return data;
    }
    static void ValidateOutputList(CopyPreview preview)
    {
        if(preview.Ticket==null)return;
        if(preview.Reason!="" || preview.Audit.Blocked!=0 || preview.Files.Length is 0 or >128 || !preview.Audit.ReadOnly ||
            preview.Label.Length>120 || preview.Label.IndexOfAny(['/','\\',':'])>=0 ||
            preview.Files.Any(f=>f.Name.IndexOfAny(['/','\\',':'])>=0 || f.Sha256.Length!=64 || f.OriginalSha256.Length!=64 ||
                f.Input<0 || f.Input>=preview.Audit.Items.Length) ||
            preview.Files.Sum(f=>long.Parse(f.Bytes,System.Globalization.CultureInfo.InvariantCulture))!=
                long.Parse(preview.Bytes,System.Globalization.CultureInfo.InvariantCulture))throw RegisterChanged();
    }
    public async Task<CopyPreview> PlanCopiesAsync(CopyRequest input)
    {
        var gen=sessionEpoch;
        var data=await Studio.PreviewCopiesAsync(input,lifetime.Token);
        if(gen!=sessionEpoch || !Local || input.Label!=data.Label || input.Scope.Stamp!=data.Audit.Stamp)throw RegisterChanged();
        ValidateOutputList(data);return data;
    }
    public async Task<CopyPreview> RecoverCopiesAsync(CopyRun prior)
    {
        var gen=sessionEpoch;
        var data=await Studio.ResumeCopiesAsync(prior.Id,lifetime.Token);
        if(gen!=sessionEpoch || !Local || prior.Label!=data.Label || data.Files.Length!=prior.Total)throw RegisterChanged();
        ValidateOutputList(data);return data;
    }
    public async Task<CopyRun> PublishCopiesAsync(CopyPreview preview,CopyRun? prior,bool authorized,
        Func<bool> stop,Action<CopyRun> update)
    {
        if(!authorized || preview.Ticket==null || stop())throw RegisterChanged();
        ValidateOutputList(preview);
        var gen=sessionEpoch;
        var id=prior?.Id??Guid.NewGuid().ToString("N");
        var run=(await Studio.AcceptCopiesAsync(preview.Ticket,id,lifetime.Token)).Run;
        if(run.Id!=id || run.Label!=preview.Label || run.Total!=preview.Files.Length || (prior!=null && prior.Proof!=run.Proof))
            throw RegisterChanged();
        update(run);
        while(run.Phase=="preparing")
        {
            if(gen!=sessionEpoch || !Local)throw RegisterChanged();
            var next=await MoveBatchAsync(run,stop()?"pause":"next");
            if(next.Step==run.Step || next.Done<run.Done || next.Done>run.Done+1)throw RegisterChanged();
            run=next;update(run);await Task.Yield();
        }
        if(run.Phase is not ("complete" or "paused"))throw RegisterChanged();
        return run;
    }
    public async Task<CopyRun> MoveBatchAsync(CopyRun run,string action)
    {
        var response=(await Studio.MoveCopiesAsync(run,action,lifetime.Token)).Run;
        if(run.Id!=response.Id||run.Proof!=response.Proof||run.Total!=response.Total||response.Done>response.Total)
            throw RegisterChanged();
        return response;
    }
    public async Task<CopyRun[]> ProductionHistoryAsync()=>(await Studio.CopiesAsync(lifetime.Token)).Items;
    public Task<CopyReceipt> ReceiptAsync(CopyRun run)=>Studio.ReceiptAsync(run.Id,lifetime.Token);
    public async Task<string> RecordMaterialsAsync(WorkshopScope request,string approvedText)
    {
        var confirmed=await ReviewInputsAsync(request);
        if(confirmed.Blocked>0 || confirmed.Stamp!=request.Stamp || !InCurrentCatalog(request.Stamp))throw RegisterChanged();
        return Studio.SaveMaterialPlan(approvedText);
    }
}

public static class WorkshopText
{
    public static readonly string[] Roles=["baseColor","normal","roughness","smoothness","metallic","occlusion","height","opacity","orm"];
    public static string Role(string key)=>key switch
    {
        "orm"=>"ORM","metalRough"=>TextOf("金属与粗糙度"),"smoothness"=>TextOf("光滑度"),_=>Workspace.TextureUse(key)
    };
    public static string Severity(string v)=>v switch{
        "block"=>TextOf("阻断"),"warning"=>TextOf("注意"),"suggest"=>TextOf("建议"),_=>TextOf("待核实")};
    public static string Note(string key)=>key switch{
        "type"=>TextOf("规范未允许此格式"),"name"=>TextOf("名称无效、过长或为系统保留名"),
        "rename"=>TextOf("建议名称"),"noRights" or "linkedRights"=>TextOf("制作权限受限或登记冲突"),
        "rights"=>TextOf("需自行核实制作权限"),"ueEvidence"=>TextOf("包信息未完整核实"),
        "engine"=>TextOf("未取得引擎版本"),"version"=>TextOf("与目标 UE 版本不同"),
        "bridgeOnly"=>TextOf("UE 包只作建议，改名须在编辑器内完成"),
        "conversion"=>TextOf("进入 UE 前需转换"),"incomplete"=>TextOf("来源或外链信息不完整"),
        "height"=>TextOf("高度（毫米）"),"triangles"=>TextOf("三角形"),"slots"=>TextOf("材质槽"),
        "engineChecks"=>TextOf("UV、碰撞、Nanite、实际材质和动态引用需在引擎核实"),
        "partial"=>TextOf("超过核对范围，请减小批次"),"pixels"=>TextOf("超过目标长边"),
        "usage"=>TextOf("贴图用途待指定"),"ambiguous"=>TextOf("存在多种贴图用途"),
        "hint"=>TextOf("用途仅由名称推测"),"missing"=>TextOf("缺件或不唯一"),
        "stale" or "inputsChanged"=>TextOf("来源已变化，请重新扫描后再试"),
        "budget"=>TextOf("超出本版处理上限，请拆分批次"),"adviceOnly"=>TextOf("此格式的外链无法安全改写，只列建议"),
        "mount"=>TextOf("挂载冲突或待核对"),"scripted"=>TextOf("含脚本线索"),"soft"=>TextOf("需核对软引用"),
        "lod"=>"LOD","slotMapping"=>TextOf("材质槽对应关系未知"),"pending"=>TextOf("待解析"),
        "interchange"=>TextOf("与另一件原名相同，将在新目录交换命名"),
        "conflict"=>TextOf("多个输入指向同一名称"),"options"=>TextOf("请核对批次名称和处理选项"),
        "blockedItems"=>TextOf("有阻断项，请更正或排除"),"sizeMismatch"=>TextOf("尺寸不同，请明确是否重采样"),
        "confirmLinear"=>TextOf("请确认掩码是线性数据"),"missingChannel"=>TextOf("未选择通道，或源图缺少该通道"),
        "notImage"=>TextOf("请选择图片输入"),"range"=>TextOf("数值超出本次转换范围"),
        "edgeLimit"=>TextOf("超过项目长边上限"),"normalConvention"=>TextOf("法线方向与项目规范不一致"),
        "noOutput"=>TextOf("没有可安全写出的副本"),"targetConflict"=>TextOf("目标已存在、与来源重叠或无法核对"),
        "space"=>TextOf("空间不足，需预留 80 GiB"),"missingReference"=>TextOf("无法在副本中还原全部外链"),
        _=>TextOf("当前组合无法安全处理")
    };
    public static string Phase(string phase)=>phase switch{
        "accepted"=>TextOf("已确认"),"preparing"=>TextOf("准备副本"),"writing"=>TextOf("正在暂存"),
        "prepared"=>TextOf("已校验"),"publishing"=>TextOf("正在提交"),"paused"=>TextOf("已暂停"),
        "complete"=>TextOf("已完成"),"held"=>TextOf("已撤回"),"parking"=>TextOf("正在撤回"),
        "restoring"=>TextOf("正在恢复"),_=>TextOf("待核实")
    };
}
