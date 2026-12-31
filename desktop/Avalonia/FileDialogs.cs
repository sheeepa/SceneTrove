using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed class FileDialogs(StudioWindow owner,StudioShell model)
{
    IFileTransfer Files => model.Transfer ?? throw new ReadFailure("not_available");
    string Notice => Say("只提供原件，不带依赖。粘贴或保存由接收方完成。", "Original files only. Dependencies are excluded. The receiver handles saving.");
    internal const DragDropEffects Outbound = DragDropEffects.Copy;
    bool dragging;
    internal Func<Window,string,Task<string?>> SelectManagedFolder {get;set;}=FolderAsync;

    public void Attach(Control handle)
    {
        DragDrop.SetAllowDrop(owner,true);
        owner.AddHandler(DragDrop.DragOverEvent,(_,e)=>
        {
            e.DragEffects=!dragging && !model.Tasks.Busy && e.DataTransfer.Contains(DataFormat.File)
                ? e.DragEffects & DragDropEffects.Copy : DragDropEffects.None;
            e.Handled=true;
        });
        owner.AddHandler(DragDrop.DropEvent,(_,e)=>
        {
            e.Handled=true;
            if (dragging || model.Tasks.Busy || !e.DragEffects.HasFlag(DragDropEffects.Copy)) return;
            e.DragEffects=DragDropEffects.Copy;
            string[] paths;
            try { paths=LocalPaths(e.DataTransfer); }
            catch { model.Inform(Say("请选择本机文件。","Select local files.")); return; }
            owner.Run(()=>CollectAsync(paths));
        });
        PointerPressedEventArgs? press=null;
        handle.PointerPressed+=(_,e)=>
        {
            if (e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
            {
                press=e;
                e.Pointer.Capture(handle);
                e.Handled=true;
            }
        };
        handle.PointerReleased+=(_,e)=>{press=null;e.Pointer.Capture(null);};
        handle.PointerCaptureLost+=(_,_)=>press=null;
        handle.PointerMoved+=(_,e)=>
        {
            if (press is not {} start || !e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed ||
                ((Avalonia.Vector)(e.GetPosition(handle)-start.GetPosition(handle))).Length<6) return;
            press=null;
            e.Pointer.Capture(null);
            owner.Run(()=>OfferAsync(false,start));
        };
    }

    internal static string[] LocalPaths(IDataTransfer transfer) =>
        (transfer.TryGetFiles() ?? []).Select(f=>f.TryGetLocalPath()??throw new ReadFailure("unsafe_path")).ToArray();

    public async Task ChooseAsync(bool folders)
    {
        IReadOnlyList<IStorageItem> selection=folders
            ? await owner.StorageProvider.OpenFolderPickerAsync(new(){Title=model.L.CollectFolder,AllowMultiple=true})
            : await owner.StorageProvider.OpenFilePickerAsync(new(){Title=model.L.Collect,AllowMultiple=true});
        try { await CollectAsync(selection.Select(f=>f.TryGetLocalPath()??throw new ReadFailure("unsafe_path")).ToArray()); }
        finally { foreach(var item in selection) item.Dispose(); }
    }

    public async Task CollectAsync(string[] paths,string? parent=null)
    {
        if (paths.Length==0) return;
        parent??=await SelectManagedFolder(owner,Say("选受管资产空间，将新建子目录","Choose a managed location for a new subfolder"));
        if (parent==null) return;
        await ReviewAsync((name,ct)=>Files.CollectAsync(paths,parent,name,ct));
    }

    public async Task ExportAsync()
    {
        var picks=await model.SelectedReferencesAsync();
        var dependencies=new RadioButton{Content=Say("包含依赖","Include dependencies"),GroupName="Export"};
        var originals=new RadioButton{Content=Say("仅所选文件","Selected files only"),GroupName="Export",IsChecked=true};
        if (!await ShowAsync(owner,model.L.Export,Stack(originals,dependencies,
            Text(Say("只写入新目录。导出 UE 文件不会修改工程，也不能证明引擎能加载。",
                "Exports go into a new folder. UE files remain uninstalled and engine loading is unverified."),true)),
            Say("选择位置","Choose folder"),535,340)) return;
        var parent=await FolderAsync(owner,Say("选择导出位置","Export to"));
        if (parent==null) return;
        await ReviewAsync((name,ct)=>Files.ExportAsync(picks,dependencies.IsChecked==true,parent,name,ct));
    }

    internal async Task ReviewAsync(Func<string?,CancellationToken,Task<TransferPlan>> preview)
    {
        string? leaf=null;
        while(true)
        {
            TransferPlan plan=null!;
            await model.Tasks.RunAsync(Say("核对文件和可用空间","Checking files and free space"),async ct=>plan=await preview(leaf,ct));
            var missing=plan.Files.Where(f=>f.NeedsRights!=null).Select(f=>f.NeedsRights!.Value).ToArray();
            bool permissions=missing.Length is >0 and <=128 && model.Rights!=null;
            string name=Path.GetFileName(plan.Target);
            var target=new TextBox{Text=name,MaxLength=160};
            var detail=Stack(Text(Say($"{plan.Files.Length:N0} 个文件    {plan.Bytes:N0} 字节",$"{plan.Files.Length:N0} files    {plan.Bytes:N0} bytes")),
                Text(Path.GetDirectoryName(plan.Target)!,true),target,
                Text(plan.Intake ? Say("复制到上述新目录，校验后链接。原件留在原处。","Copy into this new folder and link after verification. Originals stay in place.") :
                    plan.Dependencies ? Say("保留来源结构，共用依赖只写一份。动态引用仍须核实。","Keeps source paths and a single copy of shared dependencies. Check dynamic references.") :
                    Say("只导出所选原件，不补依赖。请自行确认使用许可。","Copies selected originals only. Check usage terms and any missing dependencies."),true));
            if (plan.Skipped>0) detail.Children.Add(Text(Say($"跳过 {plan.Skipped} 个非资产文件。",$"Skipped {plan.Skipped} non-asset files.")));
            var rows=plan.Files.Select(f=>(f.Duplicate ? Say("内容相同","Duplicate") : f.SameName ? Say("同名异件","Same name") :
                f.NeedsRights!=null ? Say("待核许可","Review rights") : f.Selected ? Say("所选","Selected") : Say("依赖","Dependency"))
                +"    "+f.Key+"    "+f.Bytes.ToString("N0")+" B").ToArray();
            detail.Children.Add(new ListBox{ItemsSource=rows,MaxHeight=240});
            foreach(string key in plan.Problems) detail.Children.Add(Text(ExchangeDialogs.Problem(key)));
            string? action=permissions?Say("登记许可","Review rights"):plan.Ticket!=null?
                plan.Intake?Say("复制并入库","Copy and collect"):Say("确认导出","Export"):
                plan.Problems.Contains("conflict")?Say("换名复核","Check new name"):null;
            if (!await ShowAsync(owner,Say("核对文件","Review files"),detail,action,720,595)) return;
            if (target.Text?.Trim() is {Length:>0} changed && changed!=name) { leaf=changed;continue; }
            if (permissions)
            {
                await RightsDialogs.EditAsync(owner,model.Rights!,missing);
                continue;
            }
            if (plan.Ticket==null) return;
            TransferReceipt receipt=null!;
            await model.Tasks.RunAsync(Say("复制和逐件核验","Copying and verifying files"),
                async ct=>receipt=await Files.CommitAsync(plan.Ticket,ct));
            await CompleteAsync(receipt);
            return;
        }
    }

    async Task CompleteAsync(TransferReceipt receipt)
    {
        await model.ShowCollectedAsync(receipt);
        model.Inform(Say($"已核对 {receipt.Files} 个文件，位置 {receipt.Directory}",
            $"Verified {receipt.Files} files in {receipt.Directory}"));
    }

    public async Task HistoryAsync()
    {
        var entries=await Files.HistoryAsync(default);
        if(entries.Length==0){model.Inform(Say("还没有文件记录。","No file history yet."));return;}
        string State(string step)=>step switch
        {
            "complete"=>Say("已核对","Verified"), "verified"=>Say("待登记","Awaiting registration"),
            _=>Say("未完成，保留现场","Incomplete, files retained")
        };
        var list=new ListBox {ItemsSource=entries.Select(e=>State(e.Step)+"    "+e.Files+"    "+e.Target).ToArray(),
            MaxHeight=280,SelectedIndex=0};
        if(!await ShowAsync(owner,model.L.TransferHistory,Stack(list,Text(Say(
            "重新选择原父目录。已校验的收集批次可继续登记。未完成写入的文件保留在暂存区，请重新预览原件。",
            "Select the original parent. A verified intake can finish registration. Partial writes stay in staging. Review the originals to retry."),true)),
            Say("核实并继续","Verify and continue"),740,500) || list.SelectedIndex<0) return;
        var record=entries[list.SelectedIndex];
        if(await FolderAsync(owner,Say("选择记录中的父目录","Select the recorded parent")) is not {} folder) return;
        TransferReceipt result=null!;
        await model.Tasks.RunAsync(Say("复核副本","Verifying copies"),async ct=>result=await Files.ReconcileAsync(record.Operation,folder,ct));
        await CompleteAsync(result);
    }

    public async Task OfferAsync(bool locate,PointerPressedEventArgs? start=null)
    {
        var picks=start!=null && model.Desk.Detail?.Item is {} focus
            ? [new AssetReference(model.LibraryId,focus.AssetId,focus.Rev)] : await model.SelectedReferencesAsync();
        if (locate && picks.Length!=1) { model.Inform(Say("请只选择一件。","Select a single item.")); return; }
        using var offer=await Files.OriginalsAsync(picks,locate,default);
        if (locate)
        {
            var path=Path.GetDirectoryName(offer.Names.Single())!;
            if (!await owner.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path))) model.Inform(path);
            return;
        }
        var items=new List<IStorageItem>();
        try
        {
            foreach(var path in offer.Names)
                items.Add(await owner.StorageProvider.TryGetFileFromPathAsync(path)??throw new ReadFailure("not_available"));
            offer.Recheck();
            if(start==null)
            {
                var clipboard=owner.Clipboard??throw new ReadFailure("not_available");
                await clipboard.SetFilesAsync(items);
                model.Inform(Say("已放到剪贴板。","On clipboard. ")+Notice);
                return;
            }
            dragging=true;
            var transfer=new DataTransfer();
            foreach(var item in items) transfer.Add(DataTransferItem.CreateFile(item));
            model.Inform(Notice);
            await DragDrop.DoDragDropAsync(start,transfer,Outbound);
        }
        finally { dragging=false;foreach(var file in items) file.Dispose(); }
    }
}
