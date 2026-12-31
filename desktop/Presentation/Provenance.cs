using SceneTrove.Contracts;
using System.Text;

namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public bool CanRegister=>Local && client is IProvenance;
    IProvenance Records=>Local && client is IProvenance api?api:throw new CoreError("CapabilityDenied",TextOf("当前资料通道不能编辑来源。"));
    public static string[] Purposes=>[TextOf("本机浏览"),TextOf("项目制作"),TextOf("对外展示"),TextOf("再分发"),TextOf("模型训练")];
    public static string[] Decisions=>[TextOf("未知"),TextOf("允许"),TextOf("不允许")];
    public static string Decision(char value)=>Decisions[Math.Max(0,"?+-".IndexOf(value))];
    static CoreError RegisterChanged()=>new("RevisionConflict",TextOf("资料或登记已变化，请重新打开。"));
    public async Task<RightsSheet> ReadRightsAsync(Asset item)
    {
        var gen=sessionEpoch;
        var sheet=await Records.RightsAsync(item.AssetId,lifetime.Token);
        if(gen!=sessionEpoch || !Local || sheet.AssetId!=item.AssetId || sheet.Revision!=item.Rev ||
            Page?.ScopeEpoch!=sheet.Stamp.ScopeEpoch || sheet.Members<1 ||
            new[]{sheet.File,sheet.Pack}.Any(o=>o!=null && o.Uses.Length!=5))throw RegisterChanged();
        return sheet;
    }
    public async Task RecordAsync(RightsSheet sheet,bool wholePack,SourceCredits? entry)
    {
        if(entry!=null && (entry.Uses.Length!=5 || entry.Site.IndexOfAny(['?','#','@'])>=0 ||
            entry.Uses.Any(c=>c!='?') && (string.IsNullOrWhiteSpace(entry.Reviewer) ||
            string.IsNullOrWhiteSpace(entry.License) && string.IsNullOrWhiteSpace(entry.Proof))))
            throw new CoreError("InvalidInput",TextOf("请核对来源地址。明确用途需填写核实人和许可或凭证。"));
        if(Page?.ScopeEpoch!=sheet.Stamp.ScopeEpoch || Page.CatalogRev!=sheet.Stamp.CatalogRev || PendingRefresh)throw RegisterChanged();
        var gen=sessionEpoch;
        await Records.RecordAsync(sheet,wholePack,entry,Guid.NewGuid().ToString("N"),lifetime.Token);
        if(gen!=sessionEpoch || !Local)throw RegisterChanged();
        Notify(TextOf("仅保存在本机，不会自动启用这些用途。"));
    }
    public async Task<UsageManifest> ReadManifestAsync(Scene scene)
    {
        var gen=sessionEpoch;
        var result=await Records.ManifestAsync(scene.SceneId,scene.Revision,lifetime.Token);
        if(!CanRegister || gen!=sessionEpoch || result.Stamp.ScopeEpoch!=Desk?.ScopeEpoch ||
            Desk.Scenes.FirstOrDefault(s=>s.SceneId==scene.SceneId)?.Revision!=scene.Revision ||
            !result.Lines.Select(i=>i.Chosen).SequenceEqual(scene.Entries.Select(i=>i.Chosen)) ||
            result.Lines.Any(v=>v.Uses.Length!=5 || v.Uses.Any(c=>"?+-".IndexOf(c)<0)))throw RegisterChanged();
        return result;
    }
    public static string Redacted(UsageManifest report)
    {
        var text=new StringBuilder(TextOf("拾景 · 方案来源用途清单（脱敏）"));
        text.AppendLine().AppendLine(TextOf("按方案原顺序列出。依据本机登记，请另行核对授权。"));
        text.AppendLine(string.Join(" / ",Purposes));
        int index=0;
        foreach(var row in report.Lines)
        {
            text.Append(++index).Append("   ").Append(row.Chosen?TextOf("确定"):TextOf("备选")).Append("   ");
            if(!row.Visible){text.AppendLine(TextOf("来源不可用"));continue;}
            if(row.Changed)text.Append(TextOf("证据有变")).Append("   ");
            if(row.Conflict)text.Append(TextOf("登记冲突")).Append("   ");
            text.Append(!row.Known?TextOf("未登记"):row.File?TextOf("文件"):TextOf("资产包")).Append("   ");
            text.AppendLine(string.Join(" / ",row.Uses.Select(Decision)));
        }
        text.AppendLine().Append(TextOf("含未知用途")).Append(' ').Append(report.Lines.Count(v=>v.Visible && v.Uses.Contains('?')))
            .Append("   ·   ").Append(TextOf("登记冲突")).Append(' ').Append(report.Lines.Count(v=>v.Conflict))
            .Append("   ·   ").Append(TextOf("来源不可用")).Append(' ').Append(report.Lines.Count(v=>!v.Visible));
        return text.ToString();
    }
    public async Task<string> SaveManifestAsync(Scene scene,UsageManifest preview)
    {
        var now=await ReadManifestAsync(scene);
        if(client is not ILibraryReports writer || now.Stamp!=preview.Stamp || !now.Lines.SequenceEqual(preview.Lines))throw RegisterChanged();
        return writer.SaveManifest(Redacted(now));
    }
}
