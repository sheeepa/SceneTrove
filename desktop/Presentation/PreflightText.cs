using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public static partial class ProjectText
{
    public static string Heading(string status)=>status switch
    {
        "conflict"=>TextOf("存在冲突，未覆盖目标"),
        "needsValidation"=>TextOf("静态检查完成，仍需引擎验证"),
        _=>TextOf("静态预查未通过")
    };

    static string Problem(string code)=>code switch
    {
        "conflict"=>TextOf("路径或内容冲突，未覆盖文件。"),
        "identity"=>TextOf("缺少包或目标身份证据。"),
        "path"=>TextOf("仅支持已核实的 /Game 挂载。"),
        "class"=>TextOf("类型未知，不能按静态模型处理。"),
        "module"=>TextOf("缺少模块证据或存在不受支持的模块。"),
        "version"=>TextOf("版本未知或不兼容，需核对来源与目标的版本。"),
        "missingSoft"=>TextOf("缺少软引用目标。"),
        "missingHard"=>TextOf("缺少唯一的硬引用目标。"),
        "inheritance"=>TextOf("蓝图继承未核实，或存在循环。"),
        "truncated"=>TextOf("包证据不全或依赖图超过上限。"),
        "part"=>TextOf("无法核实主文件或附属文件。"),
        "overflow"=>TextOf("容量超过可计量范围。"),
        "open"=>TextOf("目标尚未关闭。"),
        _=>TextOf("仍有证据需要核实。")
    };

    static string Category(string code)=>code switch
    {
        "unverifiedMount"=>TextOf("未核实内容挂载"),
        "ambiguousPackage"=>TextOf("包路径存在多个候选"),
        "missingHard"=>TextOf("缺失硬引用"),
        "pluginUnverified"=>TextOf("插件声明启用，挂载尚未验证"),
        "pluginDisabled"=>TextOf("目标禁用了插件"),
        "otherMount"=>TextOf("目标挂载未知"),
        "version"=>TextOf("需核对来源版本转换"),
        "modules"=>TextOf("模块仍需核实"),
        "unsupportedType"=>TextOf("类型不支持静态传递"),
        "different"=>TextOf("目标主文件或附属文件不同"),
        _=>TextOf("仍有证据需要核实。")
    };

    static string Explain(PackageCheck check)=>Category(check.Kind)+
        (check.Argument==""?"":"   "+check.Argument);

    static string Estimate(ProjectReview review)
    {
        if(review.Status!="needsValidation" || review.Estimate is not {} cost)
            return TextOf("总量未知。不要把缺少的用量估计当成零。");
        var bytes=ulong.Parse(cost.Bytes,System.Globalization.CultureInfo.InvariantCulture);
        var shared=ulong.Parse(cost.Shared,System.Globalization.CultureInfo.InvariantCulture);
        return Phrase($"预计新增 {cost.Files:N0} 个文件，{bytes:N0} 字节。共享 {shared:N0} 字节，复用 {cost.Reused:N0} 个包。另有 {cost.Validations:N0} 项待验证。");
    }

    static IEnumerable<string> Summary(ProjectReview data)
    {
        yield return TextOf("只读预查。未启动 UE，未写入工程。清单不能授权导入、定位或撤回。");
        if(data.Conversion is {Length:>0} pending)yield return TextOf("需先转换为 UE 资产")+"  × "+pending.Length;
        if(data.Failure is {} failure)yield return Problem(failure.Reason);
        if(data.Modules.Length>0)yield return TextOf("目标声明了代码模块。请核对构建环境。未运行项目代码。");
        if(data.Ambiguous is {Length:>0} duplicates)
            yield return Phrase($"同一来源内有 {duplicates.Length} 处引用指向多个候选。");
        foreach(var group in data.Ledger.SelectMany(f=>f.Checks??[]).GroupBy(c=>c.Kind))
            yield return Category(group.Key)+"   × "+group.Count();
        var measured=data.Ledger.SelectMany(p=>p.Source)
            .Sum(f=>decimal.Parse(f.Bytes,System.Globalization.CultureInfo.InvariantCulture));
        yield return Phrase($"逐包核实的来源文件合计 {measured:N0} 字节，包含可能复用的内容。");
        yield return Estimate(data);
        yield return TextOf("引擎内容、插件挂载、加载情况及未保存的包仍需在引擎中核实。");
    }

    public static string Findings(ProjectReview data)
    {
        if(data.Ambiguous==null)return string.Join("\n",data.Notes);
        var lines=new List<string>(Summary(data));
        foreach(var item in data.Conversion??[])lines.Add(TextOf("待转换")+"   "+item.Format+"  ·  "+item.Name);
        if(data.Failure?.Chain is {Length:>0} chain)lines.Add(string.Join(" → ",chain));
        lines.AddRange(data.Ambiguous);
        if(!IsEnglish)lines.AddRange(data.Notes);
        return string.Join("\n",lines);
    }
}
