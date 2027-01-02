using Avalonia.Controls;
using Avalonia.Threading;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed partial class AccessDialogs
{
    bool reviewing;
    internal WorkspaceReview MakeReview(string[] approved,bool automatic=false)=>async (proposal,recheck,ct)=>
        await Dispatcher.UIThread.InvokeAsync(async ()=>
        {
            if(reviewing || !owner.IsVisible && !(automatic && proposal.Action.Routine) || !owner.IsEnabled || !shell.Desk.Online)
                return WorkspaceDecision.Interrupted;
            reviewing=true;
            try {return await ReviewAsync(proposal,approved,recheck,ct,automatic);}
            finally {reviewing=false;}
        });

    async Task<WorkspaceDecision> ReviewAsync(WorkspaceProposal request,string[] approved,Func<Task> recheck,CancellationToken ct,bool automatic)
    {
        var desk=shell.Desk;
        var action=request.Action;
        string title=Say(action.Chinese,action.English);
        string prompt=Say("AI 操作请求 · 核对配对码 ","AI request · Verify pairing code ")+request.Client;
        string apply=Say("仅批准本次","Approve once");
        async Task Verify()
        {
            ct.ThrowIfCancellationRequested();
            if(!owner.IsVisible && !(automatic && action.Routine) || !desk.Online || shell.LibraryId!=request.Stamp.LibraryId)
                throw new ReadFailure("not_available");
            await recheck();
            ct.ThrowIfCancellationRequested();
        }
        await Verify();
        if(action.Target==WorkspaceTarget.Library && action.Key!="link")
            return await ReviewLibraryAsync(request,approved,Verify,ct);
        if(action.Key=="link")
        {
            if(!await AskAsync(owner,title,prompt+"\n"+Say("由你选择新目录。客户端不会获得该目录的读取权限。",
                "Choose the folder yourself. This does not share the new source."),Say("选择目录","Choose folder")))
                return WorkspaceDecision.Declined;
            await Verify();
            var folder=await FolderAsync(owner,title);
            if(folder==null)return WorkspaceDecision.Declined;
            await Verify();
            bool accepted=false;
            await shell.LinkAsync(folder,async preview=>
            {
                if(!await AskAsync(owner,title,prompt+"\n"+folder+"\n"+
                    Say("链接并扫描该目录，原件保留。","Link and scan this folder. Keep originals."),apply))return false;
                await Verify();
                return accepted=true;
            });
            return accepted?WorkspaceDecision.Completed:WorkspaceDecision.Declined;
        }

        var list=await desk.ReadPacksAsync();
        if(list.ScopeEpoch!=request.Stamp.ScopeEpoch || list.CatalogRev!=request.Stamp.CatalogRev)
            throw new ReadFailure("stale_snapshot");
        Pack Resolve(PackKey? key)=>list.Items.SingleOrDefault(p=>p.SourceId==key?.SourceId &&
            p.PackId==key?.PackId && p.Generation==key?.Generation && approved.Contains(p.PackId) && !p.Hidden)
            ??throw new ReadFailure("not_available");
        var pack=Resolve(request.Pack);
        var asset=request.Asset is {} item?await desk.PackMemberAsync(item.AssetId,item.Revision,ct):null;
        if(asset!=null && (asset.SourceId!=pack.SourceId || (await desk.PackOfAsync(asset))?.PackId!=pack.PackId))
            throw new ReadFailure("stale_snapshot");
        if(asset!=null && !action.Routine)
            return await ReviewFileAsync(request,asset,approved,Verify,ct);
        var body=Stack(Text(prompt),Text(pack.Name+"   "+pack.Path));
        Func<Task> execute;
        if(action.Key is "favorite" or "unfavorite" or "pin_cover" or "auto_cover")
        {
            if(asset!=null)body.Children.Add(Text(asset.Name+"   "+asset.ObjectKey));
            execute=action.Key is "favorite" or "unfavorite" ?
                ()=>desk.FavoriteAsync(asset!.AssetId,action.Key=="favorite") : ()=>desk.PinCoverAsync(pack,asset);
        }
        else
        {
            if(list.Items.Any(p=>p.SourceId==pack.SourceId && !p.Hidden && !approved.Contains(p.PackId)))
                throw new ReadFailure("not_available");
            await desk.LoadSourcesAsync();
            var source=desk.Sources.Single(s=>s.SourceId==pack.SourceId && s.State=="active");
            body.Children.Add(Text(Say("涉及整个来源：","Entire source: ")+source.Name+"   "+source.Parent));
            if(action.Key=="scan")execute=()=>desk.ResumeSourceAsync(source);
            else if(action.Key=="cancel_scan")
            {
                if(source.Phase is not ("paused" or "failed" or "ready") || shell.Jobs==null)throw new ReadFailure("not_available");
                execute=()=>shell.Jobs.AbandonScanAsync(source.SourceId,source.Revision,ct);
            }
            else if(action.Key=="unlink")
            {
                body.Children.Add(Text(Say("停止此来源的任务并撤销访问。保留原件和已保存的选择。",
                    "Stop work and revoke source access. Keep files and saved selections.")));
                execute=async ()=>{await desk.SetSourceAsync(source,false);shell.Gallery.Invalidate();await shell.NavigateAsync("all");};
            }
            else
            {
                var panel=await desk.ReadPackSettingsAsync(source.SourceId);
                string path=action.Target==WorkspaceTarget.Source?"":pack.Path;
                if(action.Key is "restore" or "show")
                {
                    var paths=panel.Rules.Where(r=>r.Action==(action.Key=="restore"?"exclude":"hide"))
                        .Select(r=>r.Path).Distinct().ToArray();
                    if(paths.Length==0)return WorkspaceDecision.Interrupted;
                    var choose=new ComboBox {ItemsSource=paths.Select(p=>p==""?source.Name:p).ToArray(),SelectedIndex=-1};
                    if(!await Dialogs.ShowAsync(owner,title,Stack(Text(prompt),Text(source.Name),choose),
                        Say("预览影响","Review impact"),580,340,()=>choose.SelectedIndex>=0))return WorkspaceDecision.Declined;
                    path=paths[choose.SelectedIndex];
                    await Verify();
                }
                if(action.Key=="split")
                {
                    string key=asset!.ObjectKey;
                    int slash=key.LastIndexOf('/');
                    if(slash<=0 || key[..slash]==pack.Path)throw new ReadFailure("invalid_input");
                    path=key[..slash];
                }
                string value=request.Destination!=null?Resolve(request.Destination).Path:request.Title??"";
                var command=Workspace.PackEdit(panel,action.Key,path,value);
                var effect=await desk.PreviewPacksAsync(command);
                body.Children.Add(Text(path+" → "+(action.Key=="merge" && value==""?source.Name:value)));
                body.Children.Add(Text(Say($"资产包 {effect.Before} → {effect.After}，影响 {effect.Affected} 件物件和 {effect.Plans} 个方案。保留原件。",
                    $"Packs {effect.Before} → {effect.After}. Affects {effect.Affected} assets and {effect.Plans} plans. Keep originals.")));
                execute=()=>desk.ApplyPacksAsync(command);
            }
        }
        await Verify();
        bool routine=automatic && action.Routine;
        if(!routine && !await Dialogs.ShowAsync(owner,title,body,apply,620,430))return WorkspaceDecision.Declined;
        await Verify();
        await execute();
        await shell.Gallery.ReadPacksAsync();
        return WorkspaceDecision.Completed;
    }
}
