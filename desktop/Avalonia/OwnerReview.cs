using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;
using static SceneTrove.ApplicationContracts.WorkspaceDecision;

namespace SceneTrove.Studio;

internal sealed partial class AccessDialogs
{
    static string ClientPrompt(WorkspaceProposal p)=>Say("AI 请求 · 核对配对码 ","AI request · Verify pairing code ")+p.Client+"\n";
    async Task<WorkspaceDecision> ReviewFileAsync(WorkspaceProposal p,Asset file,string[] approved,Func<Task> verify,CancellationToken ct)
    {
        if(owner is not StudioWindow window || p.Asset is not {} item)throw new ReadFailure("not_available");
        var key=p.Action.Key;
        string title=Say(p.Action.Chinese,p.Action.English);
        string prompt=ClientPrompt(p)+file.Name+"\n"+file.ObjectKey;
        var once=Say("仅批准本次","Approve once");
        if(key=="archive")return await ArchiveAsync(p,verify,ct);
        if(key is "repair" or "repair_recycle" or "repair_restore")
            return await RepairAsync(p,approved,verify,ct);
        if(key=="rights")
        {
            if(!await AskAsync(owner,title,prompt,Say("核对凭证","Review evidence")))return Declined;
            await verify();
            return await RightsDialogs.EditAsync(owner,shell.Rights??throw new ReadFailure("not_available"),[item],verify)
                ?Completed:Declined;
        }
        if(key is "copy_name" or "copy_technical" or "copy_preview")
        {
            if(!await AskAsync(owner,title,prompt,once))return Declined;
            await verify();
            var clipboard=window.Clipboard??throw new ReadFailure("not_available");
            if(key=="copy_preview")
            {
                var bytes=await shell.Desk.ThumbnailAsync(file,ct);
                using var stream=new MemoryStream(bytes,false);
                using var picture=new Bitmap(stream);
                var transfer=new DataTransfer();
                var entry=new DataTransferItem();
                entry.SetBitmap(picture);
                transfer.Add(entry);
                await verify();
                await clipboard.SetDataAsync(transfer);
            }
            else
            {
                var text=key=="copy_name"?file.Name:DesktopExchange.Technical(file,await shell.Desk.InspectPackageAsync(file));
                await verify();
                await clipboard.SetTextAsync(text);
            }
            await clipboard.FlushAsync();
            return Completed;
        }
        var service=shell.Transfer??throw new ReadFailure("not_available");
        using var offer=await service.OriginalsAsync([item],key is "locate" or "copy_path",ct);
        var location=offer.Names.Single();
        string warning=key is "open_asset" or "open_with"?
            Say("只打开可信文件。外部应用可能修改原件。","Open only trusted files. Other apps may modify the original."):
            Say("路径或文件可能被其他本机应用读取。","Other local applications may read the file or path.");
        if(!await AskAsync(owner,title,ClientPrompt(p)+location+"\n"+warning,once))return Declined;
        await verify();
        offer.Recheck();
        switch(key)
        {
            case "locate":
                return await owner.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(Path.GetDirectoryName(location)!))?Completed:Interrupted;
            case "open_asset":case "open_with":
                if(!AssociatedFiles.Supported(location))throw new ReadFailure("unsupported_file");
                bool launched=key=="open_asset"?await owner.Launcher.LaunchFileInfoAsync(new FileInfo(location)):
                    AssociatedFiles.Choose(owner.TryGetPlatformHandle()?.Handle??IntPtr.Zero,location);
                return launched?Completed:Interrupted;
            case "copy_path":
                await (window.Clipboard??throw new ReadFailure("not_available")).SetTextAsync(location);
                return Completed;
            case "copy_file":
                using(var storage=await owner.StorageProvider.TryGetFileFromPathAsync(location)??throw new ReadFailure("not_available"))
                {
                    await verify();
                    offer.Recheck();
                    await (window.Clipboard??throw new ReadFailure("not_available")).SetFilesAsync([storage]);
                }
                return Completed;
            default:throw new ReadFailure("invalid_input");
        }
    }

    async Task<WorkspaceDecision> ReviewLibraryAsync(WorkspaceProposal p,string[] approved,Func<Task> verify,CancellationToken ct)
    {
        var desk=shell.Desk;
        var key=p.Action.Key;
        var title=Say(p.Action.Chinese,p.Action.English);
        var prompt=ClientPrompt(p);
        var once=Say("仅批准本次","Approve once");
        if(key is "library_open" or "library_create" or "library_restore")
            return await LibraryAsync(p,verify);
        if(key is "collect_files" or "collect_folder" or "paste_reference")
        {
            if(owner is not StudioWindow window || !await AskAsync(owner,title,prompt+title,once))return Declined;
            await verify();
            if(key=="paste_reference"){await window.FileActions.PasteAsync();return Completed;}
            var picker=owner.StorageProvider;
            IReadOnlyList<IStorageItem> paths=key=="collect_folder"?
                await picker.OpenFolderPickerAsync(new(){Title=title,AllowMultiple=true}):
                await picker.OpenFilePickerAsync(new(){Title=title,AllowMultiple=true});
            try
            {
                if(paths.Count==0 || await window.Transfers.SelectManagedFolder(owner,Say("选择受管目录","Choose a managed location")) is not {} parent)return Declined;
                await verify();
                var files=shell.Transfer??throw new ReadFailure("not_available");
                var plan=await files.CollectAsync(paths.Select(x=>x.TryGetLocalPath()??throw new ReadFailure("unsafe_path")).ToArray(),parent,null,ct);
                if(plan.Ticket==null)throw new ReadFailure("not_available");
                if(!await Dialogs.ShowAsync(owner,title,Stack(Text(prompt+plan.Target+"\n"+plan.Bytes+" B"),
                    Text(string.Join("\n",plan.Files.Select(f=>f.Key)))),once,700,570))return Declined;
                await verify();
                await shell.ShowCollectedAsync(await files.CommitAsync(plan.Ticket,ct));
                return Completed;
            }
            finally {foreach(var path in paths)path.Dispose();}
        }

        if((await desk.ReadPacksAsync()).Items.Any(x=>x.Hidden || !approved.Contains(x.PackId)))throw new ReadFailure("not_available");
        async Task<bool> Confirm(string detail)
        {
            if(!await AskAsync(owner,title,prompt+detail,once))return false;
            await verify();
            return true;
        }
        switch(key)
        {
            case "restore_archive":return await ArchiveAsync(p,verify,ct);
            case "editor_search":
                var cpu=shell.Models as IInteractiveCpu??throw new ReadFailure("not_available");
                var gate=await cpu.ReviewEditorAsync(!cpu.EditorAllowed,ct);
                if(!await Confirm(gate.Enabled?Say("允许本次开库期间，在空闲的 UE 编辑器旁使用 CPU 查找。不会读取工程。",
                    "Allow CPU search alongside the idle editor for this session. No project access."):
                    Say("结束本次并行查找许可。","End concurrent search for this session.")))return Declined;
                await gate.Confirm(ct);
                break;
            case "project_reconcile":case "project_return":
            case "project_undo":case "reconnect":case "reconcile":
                return await RecoveryAsync(p,verify,ct);
            case "backup_to":
                if(await FolderAsync(owner,prompt+title) is not {} output || !await Confirm(output))return Declined;
                await desk.BackupAsync(output);
                break;
            case "retention":
                if(!int.TryParse(p.Title,out var keep) || keep is <0 or >90)throw new ReadFailure("invalid_input");
                if(!await Confirm(Say($"保留 {keep} 份自动备份，0 表示停用。旧的自动备份可能轮换清除。",
                    $"Keep {keep} daily backups. Zero disables automatic backups. Older backups may rotate out.")))return Declined;
                await (desk.Backups??throw new ReadFailure("not_available")).SetRetentionAsync(keep,Guid.NewGuid().ToString("N"),ct);
                break;
            case "preset_remove":
                var preset=(await desk.ValidatorsAsync()).Single(x=>x.Id==p.Title);
                if(!await Confirm(preset.Id+" v"+preset.Version))return Declined;
                await desk.SetExtensionAsync(preset.Id,preset.Generation,"remove");
                break;
            case "preset_import":
                if(await FileAsync(owner,prompt+title,"*.stcheck") is not {} file)return Declined;
                var info=await desk.PreviewExtensionAsync(file);
                var old=(await desk.ValidatorsAsync()).SingleOrDefault(x=>x.Id==info.Id);
                if(!await Confirm(file+"\n"+info.Id+" v"+info.Version+"\n"+info.Digest))return Declined;
                await desk.SetExtensionAsync(info.Id,old?.Generation??"0","install",file,info.Digest);
                break;
            case "model_folder":case "model_import":
                var models=shell.Models??throw new ReadFailure("not_available");
                var package=key=="model_folder"?await FolderAsync(owner,prompt+title):
                    await FileAsync(owner,prompt+title,"*.stpack","*.stmodel");
                if(package==null)return Declined;
                var offer=await models.InspectAsync(package,ct);
                if(!await Confirm(package+"\n"+offer.Name+" "+offer.Revision+"\n"+offer.Source+"\n"+offer.License))return Declined;
                await models.ImportAsync(offer.Ticket,null,ct);
                break;
            case "model_enable":case "model_disable":
                var center=shell.Models??throw new ReadFailure("not_available");
                var component=(await center.StatusAsync(ct)).Components.Single(c=>c.Role==p.Title);
                if(!await Confirm(component.Role+" · "+component.State))return Declined;
                if(!(await center.StatusAsync(ct)).Components.Contains(component))throw new ReadFailure("stale_snapshot");
                await verify();
                await center.EnableAsync(component.Role,key=="model_enable",null,ct);
                break;
            case "model_rollback":
                var provider=shell.Models??throw new ReadFailure("not_available");
                var jobs=shell.Jobs??throw new ReadFailure("not_available");
                var index=(await provider.StatusAsync(ct)).Previous??throw new ReadFailure("not_available");
                var config=await jobs.InspectAsync(ct);
                if(!await Confirm(index.ProfileId+" · "+index.Generation+"\n"+Say("暂停自动索引","Disable automatic indexing")))return Declined;
                if(index!=(await provider.StatusAsync(ct)).Previous || config.Settings!=(await jobs.InspectAsync(ct)).Settings)
                    throw new ReadFailure("stale_snapshot");
                await verify();
                await jobs.ConfigureAsync(config.Settings with {Automatic=false},ct);
                await provider.RollbackAsync(ct);
                break;
            default:throw new ReadFailure("invalid_input");
        }
        return Completed;
    }
}
