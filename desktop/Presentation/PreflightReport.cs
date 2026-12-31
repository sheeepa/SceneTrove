using System.Globalization;
using System.Text;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public bool CanSaveReport=>CanInspect && client is IInspectionReports {ReportsAvailable:true};

    public async Task<string> ExportPreflightAsync(Scene scene,string descriptor,ProjectReview displayed,
                                                   Func<bool> stillDisplayed)
    {
        bool Current()=>CanSaveReport && !PendingRefresh && !Saving && stillDisplayed() &&
            displayed.ScopeEpoch==Desk?.ScopeEpoch && displayed.CatalogRev==Page?.CatalogRev;
        if(!Current() || client is not IInspectionReports writer)
            throw new CoreError("RevisionConflict",TextOf("方案或资料已变化，请重新核对后预查。"));
        var latest=await InspectAsync(scene,descriptor);
        if(!Current() || !ProjectText.SameEvidence(displayed,latest))
            throw new CoreError("RevisionConflict",TextOf("预查依据已变化，请重新读取方案。"));
        return writer.SavePreflight(descriptor,ProjectText.Redacted(latest));
    }
}

public static partial class ProjectText
{
    // Equality here is deliberately stronger than matching the list of chosen items.
    // There is never a file destination, receipt or execute request in the HTTP body.
    public static bool SameEvidence(ProjectReview a,ProjectReview b)
    {
        static bool Same<T>(T[]? left,T[]? right)=>left==null?right==null:right!=null && left.SequenceEqual(right);
        static bool Item(PackageFacts x,PackageFacts y)=>
            x.SourceId==y.SourceId && x.AssetId==y.AssetId && x.Key==y.Key && x.Package==y.Package &&
            x.Engine==y.Engine && x.Mount==y.Mount && x.ClassName==y.ClassName && x.Comparison==y.Comparison &&
            Same(x.Warnings,y.Warnings) && Same(x.Checks,y.Checks) && Same(x.Hard,y.Hard) && Same(x.Soft,y.Soft) &&
            Same(x.Chain,y.Chain) && Same(x.Roots,y.Roots) && Same(x.Source,y.Source) && Same(x.Target,y.Target);
        return a.ReadOnly && b.ReadOnly && a.SceneId==b.SceneId && a.Revision==b.Revision &&
            a.ScopeEpoch!=null && a.CatalogRev!=null && a.ScopeEpoch==b.ScopeEpoch && a.CatalogRev==b.CatalogRev &&
            a.Name==b.Name && a.Engine==b.Engine && a.DescriptorHash==b.DescriptorHash &&
            a.ContentIdentity==b.ContentIdentity && a.Status==b.Status && a.Message==b.Message &&
            a.Failure?.Reason==b.Failure?.Reason && Same(a.Failure?.Chain,b.Failure?.Chain) &&
            a.Estimate==b.Estimate && Same(a.Ambiguous,b.Ambiguous) && Same(a.Approved,b.Approved) && Same(a.Conversion,b.Conversion) &&
            Same(a.Plugins,b.Plugins) && Same(a.Modules,b.Modules) && Same(a.Notes,b.Notes) &&
            a.Ledger.Length==b.Ledger.Length && a.Ledger.Zip(b.Ledger).All(p=>Item(p.First,p.Second));
    }

    static string VersionNumber(string value)
    {
        var parts=value.Split('.');
        if(parts.Length is 2 or 3 && parts.All(p=>p.Length is 1 or 2 && p.All(char.IsAsciiDigit)))return value;
        return "?";
    }

    // Positive projection. Only program labels, ordinal references, versions and counts leave the view.
    public static string Redacted(ProjectReview review)
    {
        if(!review.ReadOnly || review.Status is not ("blocked" or "conflict" or "needsValidation") ||
            review.Ambiguous==null || review.Ledger.Length>1024 ||
            (review.Ledger.Length==0 && (review.Status!="blocked" || review.Approved.Length==0 ||
             review.Conversion==null || !review.Conversion.Select(c=>c.AssetId).SequenceEqual(review.Approved))) ||
            review.Ledger.Any(p=>p.Checks==null || p.Checks.Length!=p.Warnings.Length) ||
            !ulong.TryParse(review.Revision,NumberStyles.None,CultureInfo.InvariantCulture,out var revision))
            throw new CoreError("Blocked",TextOf("仍有证据需要核实。"));

        var text=new StringBuilder();
        text.AppendLine(TextOf("拾景 · 工程依赖清单（脱敏）"));
        text.AppendLine(Heading(review.Status));
        text.AppendLine(Phrase($"方案版次 {revision}   ·   目标 UE {VersionNumber(review.Engine)}"));
        text.AppendLine(Phrase($"确定 {review.Approved.Length} 件    涉及 {review.Ledger.Length} 个包    硬引用 {review.Ledger.Sum(x=>x.Hard.Length)}    软引用 {review.Ledger.Sum(x=>x.Soft.Length)}    插件声明 {review.Plugins.Length}"));
        foreach(var line in Summary(review))text.AppendLine(line);
        text.AppendLine();
        text.AppendLine(TextOf("P 为本次完整清单中的包序号，S 为来源序号。? 表示清单内无法唯一对应。"));
        text.AppendLine(TextOf("只保留编号、版本、数量和检查结果。未包含名称、路径、备注或凭据。"));

        var sources=review.Ledger.Select(p=>p.SourceId).Distinct(StringComparer.Ordinal)
            .Select((id,i)=>(id,i)).ToDictionary(pair=>pair.id,pair=>pair.i+1,StringComparer.Ordinal);
        var indices=new Dictionary<(int,string),int>();
        for(int i=0;i<review.Ledger.Length;i++)
        {
            var f=review.Ledger[i];
            var key=(sources[f.SourceId],f.Package.ToUpperInvariant());
            if(!indices.TryAdd(key,i+1))indices[key]=0;
        }
        var chosen=review.Approved.ToHashSet(StringComparer.Ordinal);
        for(int i=0;i<review.Ledger.Length;i++)
        {
            var f=review.Ledger[i];
            int source=sources[f.SourceId];
            string Links(string[] values)=>string.Join(", ",values.Select(item=>
                indices.TryGetValue((source,item.ToUpperInvariant()),out int entry) && entry>0?"P"+entry:"?"));
            var role=f.AssetId!=null && chosen.Contains(f.AssetId)?TextOf("已确定"):TextOf("依赖包");
            text.AppendLine();
            text.AppendLine($"P{i+1}   S{source}   {role}   UE {VersionNumber(f.Engine)}   ·   {Label(f)}");
            text.AppendLine(Phrase($"来源文件 {f.Source.Length}   ·   目标文件 {f.Target.Length}   ·   警告 {f.Warnings.Length}"));
            foreach(var group in f.Checks!.GroupBy(check=>check.Kind))
                text.AppendLine("  "+Category(group.Key)+"   × "+group.Count());
            text.AppendLine(Phrase($"硬引用   {f.Hard.Length}")+"   "+Links(f.Hard));
            text.AppendLine(Phrase($"软引用   {f.Soft.Length}")+"   "+Links(f.Soft));
        }
        return text.ToString();
    }
}
