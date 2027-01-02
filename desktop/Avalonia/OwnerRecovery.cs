using Avalonia.Controls;
using SceneTrove.ApplicationContracts;
using SceneTrove.Client;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Language;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.ApplicationContracts.WorkspaceDecision;

namespace SceneTrove.Studio;

internal sealed partial class AccessDialogs
{
    async Task<WorkspaceDecision> ArchiveAsync(WorkspaceProposal p,Func<Task> verify,CancellationToken ct)
    {
        string title=Say(p.Action.Chinese,p.Action.English);
        var exchange=shell.Exchange??throw new ReadFailure("not_available");
        string? archive=null;
        if(p.Action.Key=="restore_archive")
        {
            archive=await FolderAsync(owner,ClientPrompt(p)+title);
            if(archive==null)return Declined;
        }
        var parent=await FolderAsync(owner,ClientPrompt(p)+Say("选择独立目标目录","Choose a separate destination"));
        if(parent==null)return Declined;
        await verify();
        var plan=archive==null?await exchange.PreviewArchiveAsync([p.Asset!.Value],parent,ct):
            await exchange.PreviewRestoreAsync(archive,parent,ct);
        if(plan.Ticket==null || plan.Files.Any(f=>!f.Allowed))throw new ReadFailure("not_available");
        var body=Stack(Text(ClientPrompt(p)+plan.Destination),Text(plan.Bytes+" B"),
            Text(string.Join("\n",plan.Files.Select(f=>f.RelativePath))));
        if(!await Dialogs.ShowAsync(owner,title,body,shell.L.Apply,720,540))return Declined;
        await verify();
        await exchange.PublishAsync(plan.Ticket,ct);
        return Completed;
    }

    async Task<WorkspaceDecision> LibraryAsync(WorkspaceProposal p,Func<Task> verify)
    {
        if(owner is not StudioWindow {Layout:{} layout})throw new ReadFailure("not_available");
        string title=Say(p.Action.Chinese,p.Action.English);
        if(!await AskAsync(owner,title,ClientPrompt(p)+Say("由你指定位置。新窗口不继承当前 AI 权限。",
            "Choose the location yourself. The new window will not inherit AI access."),shell.L.OK))return Declined;
        await verify();
        bool restored=false;
        bool create=p.Action.Key=="library_create";
        var path=p.Action.Key=="library_restore"?
            await MigrationDialogs.RunAsync(owner,layout.Account,verify,()=>restored=true):await FolderAsync(owner,title);
        if(path==null)return restored?Completed:Declined;
        if(p.Action.Key=="library_restore")restored=true;
        var choice=create?layout.Homes.Suggest(path):layout.Homes.Reconnect(path);
        if(!await AskAsync(owner,title,ClientPrompt(p)+choice.Folder+"\n"+Say("单独打开，保留当前库和启动设置。",
            "Open separately. Keep the active library and startup preference."),shell.L.OK))return restored?Completed:Declined;
        await verify();
        var session=await StudioSession.OpenAsync(choice,layout.Account,async ()=>
        {
            if(!await AskAsync(owner,title,choice.Folder+"\n"+Say("先备份再升级。旧版无法打开升级后的库。",
                "Back up before upgrading. Older versions cannot open the upgraded library."),shell.L.OK))return false;
            await verify();
            return true;
        },layout);
        try
        {
            var window=new StudioWindow(session.Model,english=>LanguageSettings.Write(layout.Settings,english))
                {Layout=layout,StopSession=session.DisposeAsync};
            window.Show();
        }
        catch {await session.DisposeAsync();throw;}
        return Completed;
    }

    async Task<WorkspaceDecision> RepairAsync(WorkspaceProposal p,string[] approved,Func<Task> verify,CancellationToken ct)
    {
        string title=Say(p.Action.Chinese,p.Action.English);
        var model=new RelationViewModel(shell.Relations??throw new ReadFailure("not_available"),p.Asset!.Value);
        await model.LoadAsync(ct);
        if(model.Graph.Truncated || model.Nodes.Values.Any(n=>!approved.Contains(n.PackId)))throw new ReadFailure("not_available");
        var body=Stack(Text(ClientPrompt(p)),Text(model.FilePath));
        if(p.Action.Key!="repair")
        {
            await model.HistoryAsync(ct);
            var list=new ComboBox {ItemsSource=model.Receipts.Select(r=>r.Directory+" · "+r.State).ToArray()};
            body.Children.Add(list);
            if(!await Dialogs.ShowAsync(owner,title,body,shell.L.Apply,700,400,()=>list.SelectedIndex>=0))return Declined;
            await verify();
            await model.MoveCopyAsync(model.Receipts[list.SelectedIndex].Operation,p.Action.Key=="repair_restore",ct);
            return Completed;
        }
        var choices=new List<Action>();
        foreach(var edge in model.Broken)
        {
            var candidates=edge.Candidates.Where(c=>c.Allowed && approved.Contains(c.File.PackId)).ToArray();
            if(candidates.Length==0)throw new ReadFailure("not_available");
            var pick=new ComboBox {ItemsSource=candidates.Select(c=>c.File.RelativePath).ToArray(),SelectedIndex=0};
            body.Children.Add(Text(edge.TargetKey));
            body.Children.Add(pick);
            choices.Add(()=>model.Choose(edge,candidates[pick.SelectedIndex].File.Asset));
        }
        if(choices.Count==0 || !await Dialogs.ShowAsync(owner,title,body,Say("核对副本","Review copy")))return Declined;
        await verify();
        foreach(var choose in choices)choose();
        await model.InspectPlanAsync(ct);
        if(model.Preview is not {Operation:{} op} plan)throw new ReadFailure("not_available");
        if(!await Dialogs.ShowAsync(owner,title,Stack(Text(ClientPrompt(p)),Text(plan.Bytes+" B"),
            Text(string.Join("\n",plan.Files.Select(f=>f.DestinationKey)))),shell.L.Apply))return Declined;
        await verify();
        var result=await model.PublishAsync(op,ct);
        return result.Verified?Completed:Interrupted;
    }

    async Task<WorkspaceDecision> RecoveryAsync(WorkspaceProposal p,Func<Task> verify,CancellationToken ct)
    {
        string title=Say(p.Action.Chinese,p.Action.English);
        async Task<T?> Choose<T>(T[] entries,Func<T,string> name) where T:class
        {
            if(entries.Length==0)throw new ReadFailure("not_available");
            var choice=new ComboBox {ItemsSource=entries.Select(name).ToArray(),SelectedIndex=-1};
            if(!await Dialogs.ShowAsync(owner,title,Stack(Text(ClientPrompt(p)),choice),shell.L.OK,
                740,350,()=>choice.SelectedIndex>=0))return null;
            await verify();
            return entries[choice.SelectedIndex];
        }
        if(p.Action.Key=="reconnect")
        {
            await shell.Desk.LoadSourcesAsync();
            var source=await Choose(shell.Desk.Sources.Where(s=>s.State!="active").ToArray(),s=>s.Parent+" · "+s.Name);
            if(source==null)return Declined;
            if(source.State=="disconnected" && shell.Exchange is {} exchange)
            {
                var link=await exchange.PreviewLinkAsync(source.SourceId,true,ct);
                if(!await AskAsync(owner,title,ClientPrompt(p)+link.Directory+"\n"+
                    Say($"恢复登记并扫描 {link.Files} 个文件。","Restore link and rescan {link.Files} files."),shell.L.Apply))
                    return Declined;
                await verify();
                await exchange.ChangeLinkAsync(link.Ticket,ct);
                await shell.Desk.LoadSourcesAsync();
                await shell.NavigateAsync("all");
            }
            else await shell.Desk.SetSourceAsync(source,true);
            await shell.Gallery.ReadPacksAsync();
            return Completed;
        }
        if(p.Action.Key=="reconcile")
        {
            var files=shell.Transfer??throw new ReadFailure("not_available");
            var row=await Choose(await files.HistoryAsync(ct),x=>x.Target+" · "+x.Step);
            if(row==null || await FolderAsync(owner,title) is not {} parent)return Declined;
            await verify();
            await shell.ShowCollectedAsync(await files.ReconcileAsync(row.Operation,parent,ct));
            return Completed;
        }
        var projects=shell.Projects??throw new ReadFailure("not_available");
        var target=await Choose(projects.Targets(),x=>x.Label+" · "+x.Destination);
        if(target==null)return Declined;
        var trial=await Choose((await projects.HistoryAsync(target.Session,ct)).Where(r=>r.Simulated).ToArray(),
            r=>r.Operation+" · "+r.State);
        if(trial==null)return Declined;
        if(p.Action.Key=="project_reconcile")
        {
            await ProjectDialogs.ReportAsync(owner,await projects.ReconcileAsync(target.Session,trial.Operation,ct));
            return Completed;
        }
        if(p.Action.Key=="project_return")
        {
            var review=await projects.PreviewReturnAsync(target.Session,trial.Operation,[],ct);
            await Dialogs.ShowAsync(owner,title,Stack(Text(ClientPrompt(p)),
                Text(string.Join("\n",review.Items.Select(i=>i.Name+" · "+i.State)))));
            return Completed;
        }
        var preview=await projects.PreviewUndoAsync(target.Session,trial.Operation,ct);
        if(preview.Remove==0 || !await AskAsync(owner,title,ClientPrompt(p)+target.Label+"\n"+trial.Operation+"\n"+
            Say($"只撤回演练记录 {preview.Remove} 项，保留 {preview.Keep} 项。",
                $"Undo {preview.Remove} simulation records, keep {preview.Keep}."),shell.L.Apply))return Declined;
        await verify();
        await projects.UndoAsync(preview.Ticket,ct);
        return Completed;
    }
}
