using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public bool CanInspect => Local && client is IInspection && connection.Current!.Capabilities.Contains("staticReview");
    public async Task<ProjectReview> InspectAsync(Scene scene,string descriptor)
    {
        if(!CanInspect || client is not IInspection service)
            throw new CoreError("CapabilityDenied",TextOf("当前资料通道不提供真实工程预查。"));
        var generation=sessionEpoch;
        var scope=Desk?.ScopeEpoch;
        var ids=scene.Entries.Where(e=>e.Chosen).Select(e=>e.AssetId).ToArray();
        if(ids.Length==0 || ids.Any(id=>id==null))
            throw new CoreError("Blocked",TextOf("请先保存至少一个可用确定项。"));
        bool Matches() => generation==sessionEpoch && Online && Desk?.ScopeEpoch==scope &&
            Desk?.Scenes.SingleOrDefault(s=>s.SceneId==scene.SceneId) is {} saved &&
            saved.Revision==scene.Revision && saved.Entries.SequenceEqual(scene.Entries);
        if(!Matches())throw new CoreError("RevisionConflict",TextOf("确定项已更新，请重新读取方案。"));
        var response=await service.InspectAsync(scene.SceneId,scene.Revision,descriptor,lifetime.Token);
        if(!Matches() || response.SceneId!=scene.SceneId || response.Revision!=scene.Revision ||
            !response.Approved.SequenceEqual(ids) || !response.ReadOnly || (response.Ledger.Length==0 &&
                (response.Conversion==null || !response.Conversion.Select(c=>c.AssetId).SequenceEqual(ids))) ||
            (response.Conversion is {Length:>0} pending && (response.Status=="needsValidation" ||
                response.Estimate!=null || pending.Any(c=>!ids.Contains(c.AssetId)))) ||
            response.Status is not ("blocked" or "conflict" or "needsValidation"))
            throw new CoreError("RevisionConflict",TextOf("预查依据已变化，请重新读取方案。"));
        return response;
    }
}

public static partial class ProjectText
{
    public static string Label(PackageFacts item)=>item.Comparison switch
    {
        "different"=>TextOf("同名冲突"),"same"=>TextOf("文件一致"),"absent"=>TextOf("目标未见"),"unknown"=>TextOf("挂载待核"),_=>TextOf("待核对")
    };
    public static string Details(PackageFacts f,string source)
    {
        var lines=new List<string>{source+"   /   "+f.Key,
            $"UE {f.Engine}    {f.ClassName}    "+(f.Mount switch{
                "relative"=>TextOf("按 Content 推定挂载"),"matched"=>TextOf("挂载已核对"),_=>TextOf("挂载待核对")})};
        if(f.Chain is {Length:>0})lines.Add(TextOf("引用链   ")+string.Join(" → ",f.Chain));
        lines.AddRange(IsEnglish && f.Checks!=null ? f.Checks.Select(Explain) : f.Warnings);
        lines.Add(Phrase($"硬引用   {f.Hard.Length}"));lines.AddRange(f.Hard);
        lines.Add(Phrase($"软引用   {f.Soft.Length}"));lines.AddRange(f.Soft);
        void Append(string label,PackagePart[] entries)
        {
            lines.Add(label+"   "+entries.Length);
            foreach(var e in entries)lines.Add(Phrase($".{e.Extension}   {e.Bytes} 字节   SHA-256\n{e.Digest}"));
        }
        Append(TextOf("原件"),f.Source);Append(TextOf("目标"),f.Target);
        return string.Join("\n",lines);
    }
}
