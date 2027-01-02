using Avalonia.Controls;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public static class RightsDialogs
{
    public static async Task<bool> EditAsync(Window owner,IAssetRights rights,AssetReference[] assets,Func<Task>? verify=null)
    {
        if (assets.Length is 0 or >128) throw new ReadFailure("invalid_input");
        var prior=new List<UsageRights?>();
        foreach (var item in assets) prior.Add(await rights.ReadAsync(item,default));
        var first=assets.Length==1 ? prior[0] : null;
        TextBox Input(string? original,string label) => new() { Text=original,PlaceholderText=label,MaxLength=1024 };
        var source=Input(first?.Source,Say("来源或购买记录","Source or purchase record"));
        var author=Input(first?.Author,Say("作者或工作室","Author or studio"));
        var license=Input(first?.License,Say("许可名称及版本","License and version"));
        var proof=Input(first?.Evidence,Say("本机凭证位置或依据，仅保存文字","Evidence or local reference (text only)"));
        string[] values=["unknown","yes","no"];
        string[] labels=[Say("待核实","Unknown"),Say("已确认允许","Confirmed allowed"),Say("禁止","Prohibited")];
        ComboBox Choice(string? initial) => new() { ItemsSource=labels,SelectedIndex=Math.Max(0,Array.IndexOf(values,initial)) };
        var use=Choice(first?.Usage);
        var edit=Choice(first?.Processing);
        var distribute=Choice(first?.Redistribution);
        var notice=Text(Say($"为 {assets.Length} 份文件登记本次修订的来源与许可。只能依据你核实过的凭证填写。",
            $"Record rights for {assets.Length} file revisions. Use terms you have verified."),true);
        var error=Text("");
        var approval=new CheckBox { Content=Say("我已核对凭证和所选文件，确认覆盖当前记录",
            "I verified the terms and selected files. Replace their current records.") };
        bool Ready()
        {
            if (approval.IsChecked==true && (!new[]{use,edit,distribute}.Any(v=>v.SelectedIndex==1) ||
                !string.IsNullOrWhiteSpace(license.Text) && !string.IsNullOrWhiteSpace(proof.Text))) return true;
            error.Text=Say("请确认覆盖。登记允许用途时须同时填写许可和凭证。","Confirm changes. Allowed uses need both license and evidence.");
            return false;
        }
        var content=Stack(notice,source,author,license,proof,Text(Say("项目使用","Project use")),use,
            Text(Say("制作与修复副本","Processing and repairs")),edit,Text(Say("再分发","Redistribution")),distribute,approval,error);
        if (!await ShowAsync(owner,Say("来源与许可","Source and license"),content,Say("登记","Record"),620,745,Ready)) return false;
        int applied=0;
        try
        {
            for(int i=0;i<assets.Length;i++)
            {
                var item=new UsageRights(assets[i],source.Text??"",author.Text??"",license.Text??"",proof.Text??"",
                    values[use.SelectedIndex],values[edit.SelectedIndex],values[distribute.SelectedIndex]);
                if(verify!=null)await verify();
                await rights.SaveAsync(item,prior[i],Guid.NewGuid().ToString("N"),default);
                applied++;
            }
        }
        catch (Exception)
        {
            await AskAsync(owner,Say("登记中断","Update interrupted"),
                Say($"已确认 {applied} 份。请重新核对剩余文件的记录。",$"{applied} changes confirmed. Review remaining records."));
            if(verify!=null)throw;
            return false;
        }
        return true;
    }
}
