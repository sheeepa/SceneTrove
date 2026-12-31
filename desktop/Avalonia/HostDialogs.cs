using Avalonia.Controls;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static partial class ProjectDialogs
{
    static async Task<string?> HostAsync(Window owner,StudioShell model,IHostExchange exchange,
        AssetReference[] selected,int action,string? client)
    {
        if(action==5)
        {
            var page=model.Desk.Page??throw new ReadFailure("not_available");
            var stamp=new CatalogStamp(model.LibraryId,page.InstanceId,page.ScopeEpoch,page.CatalogRev);
            var records=selected.SelectMany(a=>exchange.Usage(a,stamp)).ToArray();
            var body=Stack(Text(Say("上次核实的导入记录。工程可能已发生变化，撤回前请在宿主重新核对。",
                "Historical imports only. Check the current project in the host before any withdrawal."),true));
            if(records.Length==0)body.Children.Add(Text(Say("尚无已核实的使用记录。","No verified imports yet.")));
            foreach(var item in records)
            {
                body.Children.Add(Text($"{item.Host} {item.Version}   ·   {item.ObjectName}   ·   {item.Format}   ·   {item.Action}"));
                body.Children.Add(Text($"{DateTimeOffset.FromUnixTimeSeconds(item.VerifiedUtc).ToLocalTime():g}    {item.Project[..10]}    {item.Operation}",true));
            }
            await ShowAsync(owner,Say("工程使用历史","Project history"),body);
            return null;
        }
        if(action is 3 or 4)
        {
            var parent=await FolderAsync(owner,Say("选择新导出文件夹的上级目录","Choose an export parent folder"));
            if(parent==null)return null;
            var transfer=await exchange.PrepareExportAsync(selected,parent,action==4,client,default);
            var title=action==4?Say("原件与依赖","Originals and dependencies"):Say("仅原件","Originals only");
            var review=Stack(Text(transfer.Target),
                Text(Say($"将复制 {transfer.Files.Length} 个文件，共 {transfer.Bytes:N0} 字节。仅返回已核实的数量，客户端不会收到路径。",
                    $"Copy {transfer.Files.Length} files, {transfer.Bytes:N0} bytes. The client receives verified counts only."),true),
                new ListBox{MaxHeight=250,ItemsSource=transfer.Files});
            if(!await ShowAsync(owner,title,review,client==null?Say("导出","Export"):Say("批准一次导出","Approve one export"),
                    650,480))return null;
            if(client==null)
            {
                await exchange.ConfirmAsync(transfer.Ticket,default);
                model.Desk.Notify(Say("导出完成，原件未变。","Export verified. Originals unchanged."));
            }
            return transfer.Ticket;
        }
        bool send=action==1;
        string? location=send?await FolderAsync(owner,Say("选择新归档的上级目录","Choose an archive parent folder")):
            await FileAsync(owner,Say("选择 UE 或 Blender 重开回执","Select the UE or Blender reopen receipt"),"reopened.json");
        if(location==null)return null;
        var plan=send?await exchange.PrepareFilesAsync(selected,location,client,default):
            await exchange.InspectHostAsync(selected,location,client,default);
        bool ue=send?plan.Files.Any(p=>Path.GetExtension(p).Equals(".fbx",StringComparison.OrdinalIgnoreCase)):
            plan.Target.EndsWith(".uproject",StringComparison.OrdinalIgnoreCase);
        var content=Stack(Text(ue?Say("UE · 单槽 FBX 与基础色 PNG，仅限隔离试用","UE · Single-slot FBX and base color PNG, isolated evaluation only"):"Blender"),
            Text(plan.Target),Text(send?
            Say($"将复制 {plan.Files.Length} 件，合计 {plan.Bytes:N0} 字节。请在宿主中单独确认导入。",
                $"Copy {plan.Files.Length} items, {plan.Bytes:N0} bytes. Confirm import separately in the host."):
            Say("仅登记所选修订的历史使用。文件摘要已比对，外部回执由你确认来源。",
                "Record historical use for these revisions. Check the origin of this external report before confirming."),true),
            new ListBox{MaxHeight=250,ItemsSource=plan.Files});
        if(!await ShowAsync(owner,Say("核对文件与目标","Review files and target"),content,
            client!=null?Say("委托一次","Approve once"):send?Say("创建归档","Create archive"):Say("登记回执","Record receipt"),
            665,495))return null;
        if(client==null)
        {
            await exchange.ConfirmAsync(plan.Ticket,default);
            model.Desk.Notify(send && ue?Say("在隔离 UE 工程内用 SceneTrove.Receive 选择归档清单。","Use SceneTrove.Receive in an isolated UE project to select the archive manifest."):
                send?Say("已生成归档。请在 Blender 中打开归档内的 SceneTroveArchive.json。",
                "Archive ready. Choose its SceneTroveArchive.json in Blender."):
                Say("已登记重开回执。","Reopen receipt recorded."));
        }
        return plan.Ticket;
    }
}
