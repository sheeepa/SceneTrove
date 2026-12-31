using Avalonia.Controls;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static class ExchangeDialogs
{
    internal static string Problem(string code) => code switch
    {
        "library_busy" => Say("请先关闭另一资料库。若仍有未完成的日志，请在原程序中核对。", "Close the other library. Check any pending journal in its original app."),
        "same_library" => Say("已打开这个资料库，请选择另一份库。", "This library is already open. Choose another one."),
        "invalid_library" => Say("请选择本版创建的完整 LibraryData 文件夹。", "Select a complete LibraryData folder created in this edition."),
        "stale_snapshot" or "not_available" or "source_changed" => Say("来源、文件或授权已变化，请重新核对。", "The source, files or permission changed. Review again."),
        "overlap" => Say("请选资料库和各素材来源以外的独立位置。", "Choose a separate location outside libraries and asset sources."),
        "storage_budget" or "over_budget" => Say("请缩小选区并确认目标盘预留 80 GiB。", "Select fewer assets and keep 80 GiB free on the destination."),
        "copy_not_approved" => Say("部分文件尚未核实制作副本的许可。", "Some files lack confirmed processing rights."),
        "incomplete_dependencies" => Say("引用不完整。请先打开依赖图核对缺项和冲突。", "Review missing or uncertain references in Dependencies first."),
        "unsupported_file" => Say("包含不支持独立归档的文件。", "Some files cannot be archived as independent assets."),
        "protected_target"=>Say("请在已有资料库和工程以外选择独立位置。","Choose a folder outside existing libraries and projects."),
        "conflict" => Say("目标已存在或被占用。请选择新目录。", "The destination exists or is in use. Choose a new location."),
        "archive_changed" or "invalid_archive" => Say("归档清单或文件不一致，已停止。请保留现场并核对原件。", "Archive contents do not match. Keep the files and check the originals."),
        "platform_unverified" => Say("该平台的文件操作尚未验证。", "File operations are unverified on this platform."),
        _ => Say("暂时无法完成。请核对来源、目标目录与权限。", "Check the source, destination and permissions.")
    };

    internal static TextBlock MoveNotice(MoveSummary data)=>Text(Say(
        $"将备份整个资料库，含未选档案和本机路径。仅复制清单中的原件与依赖。{data.Sources} 个来源需要重新授权，其中 {data.Offline} 个离线。清单以外的 {data.Omitted:N0} 个文件需另行保管。模型和索引不随包迁移。",
        $"The backup includes all records and local paths. Only listed files are copied. Sources to reconnect {data.Sources}, offline {data.Offline}. Keep omitted files separately ({data.Omitted:N0}). Models and indexes are excluded."),true);

    public static async Task RunAsync(Window owner, StudioShell model)
    {
        if (model.Exchange is not { } service) { model.Inform(Problem("not_available")); return; }
        var choice = new ComboBox
        {
            ItemsSource = new[] { Say("跨库查找", "Search other libraries"), Say("归档所选与依赖", "Archive selection with dependencies"),
                Say("恢复归档到新目录", "Restore an archive"), Say("移除来源登记", "Remove a source link"),
                Say("找回已移除的来源", "Restore a source link"),
                Say("资料库迁移 ZIP · 快照和所选文件", "Library migration ZIP with selected files") }, SelectedIndex = 0
        };
        var intro = Text(Say("跨库查找只读。归档和恢复只写到新目录。解除登记会保留原件和选材记录。",
            "Cross-library search is read-only. Archives and restores use new folders. Removing a link keeps files and selections."), true);
        if (!await ShowAsync(owner, Say("资料库管理", "Library tools"), Stack(choice, intro),
            Say("继续", "Continue"), 540, 295)) return;
        try
        {
            if (choice.SelectedIndex == 0)
            {
                await new ExchangeSearchWindow(service).ShowDialog(owner);
                await model.Desk.SyncDeskAsync();
            }
            else if (choice.SelectedIndex is 1 or 2 or 5) await ArchiveAsync(owner,model,service,choice.SelectedIndex==2,choice.SelectedIndex==5);
            else await RegistrationAsync(owner, model, service, choice.SelectedIndex == 4);
        }
        catch (ReadFailure e) { model.Inform(Problem(e.Code)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        { model.Inform(Problem("invalid_path")); }
    }

    static async Task ArchiveAsync(Window owner, StudioShell model, ILibraryExchange service,bool restore,bool bundle)
    {
        if (!restore && !model.AnySelection)
        { model.Inform(Say("请先在图库选择要归档的物件。", "Select assets in the gallery first.")); return; }
        string? archive = restore ? await FolderAsync(owner, Say("选择含清单的归档目录", "Choose an archive folder")) : null;
        if (restore && archive == null) return;
        var parent = await FolderAsync(owner, Say("选择独立目标位置", "Choose a separate destination"));
        if (parent == null) return;
        AssetReference[] references = restore ? [] : await model.SelectedReferencesAsync();
        await ReviewArchiveAsync(owner,model,service,archive,parent,references,bundle);
    }

    internal static async Task ReviewArchiveAsync(Window owner,StudioShell model,ILibraryExchange service,
        string? archive,string parent,AssetReference[] references,bool bundle)
    {
        bool restore=archive!=null;
        if(restore && bundle)throw new ReadFailure("invalid_input");
        while (true)
        {
            var move=bundle?service as ILibraryMove??throw new ReadFailure("not_available"):null;
            var transfer=move==null?null:await move.PreviewMoveAsync(references,parent,default);
            var plan = transfer?.Archive??(restore ? await service.PreviewRestoreAsync(archive!, parent, default) :
                await service.PreviewArchiveAsync(references, parent, default));
            var pending = plan.Files.Where(f => !f.Allowed).Select(f => f.Asset).ToArray();
            bool canReview = !restore && pending.Length is > 0 and <= 128 && model.Rights != null;
            var details = Stack(Text(bundle?
                Say($"选中及依赖 {plan.Files.Length} 份，含备份预计占用 {plan.Bytes/1048576d:N1} MiB",
                    $"Files and dependencies ({plan.Files.Length})   ·   Estimated space including backup {plan.Bytes/1048576d:N1} MiB"):
                Say($"{plan.Files.Length} 份文件，{plan.Bytes:N0} 字节", $"{plan.Files.Length} files, {plan.Bytes:N0} bytes")),
                Text(bundle?Path.Combine(plan.Destination,"SceneTrove.zip"):plan.Destination, true),
                Text(restore ? Say("只恢复文件。不会自动链接、执行或赋予许可。", "Only files are restored. No automatic linking, execution or rights.") :
                    Say("仅作本地归档。请自行保管清单，不代表获准再分发。", "Local archive only. Keep the manifest private and verify redistribution rights."), true));
            if(transfer!=null)
            {
                details.Children.Add(MoveNotice(transfer.Summary));
            }
            foreach (var issue in plan.Problems) details.Children.Add(Text(Problem(issue)));
            var rows = plan.Files.Select(file =>
                (!file.Allowed ? Say("待核许可", "Review rights") : file.Selected ? Say("选中", "Selected") : Say("依赖", "Dependency"))
                + "   ·   " + file.RelativePath[..Math.Min(8, file.RelativePath.Length)] + " / " +
                    file.RelativePath[(file.RelativePath.IndexOf('/') + 1)..] + $"   ·   {file.Bytes:N0} B").ToArray();
            details.Children.Add(new ListBox { ItemsSource = rows, MaxHeight = 300 });
            string? action = canReview ? Say("核对待处理文件的许可", "Review missing rights") : plan.Ticket != null ?
                (bundle?Say("备份并创建 ZIP","Back up and create ZIP"):
                    restore ? Say("恢复文件", "Restore files") : Say("创建归档", "Create archive")) : null;
            if (!await ShowAsync(owner, Say("确认文件清单", "Review file list"), details, action, 730, 575)) return;
            if (canReview)
            {
                await RightsDialogs.EditAsync(owner, model.Rights!, pending);
                var updated=move==null?await service.PreviewArchiveAsync(references,parent,default):
                    (await move.PreviewMoveAsync(references,parent,default)).Archive;
                if (updated.Problems.Contains("copy_not_approved")) return;
                continue;
            }
            if (plan.Ticket == null) return;
            var output=move==null?await service.PublishAsync(plan.Ticket,default):await move.CreateMoveAsync(plan.Ticket,default);
            await ShowAsync(owner, Say("文件已核对", "Files verified"),
                Stack(Text(bundle?Path.Combine(output.Directory,"SceneTrove.zip"):output.Directory), Text($"SHA-256   {output.ManifestSha256}", true)), width: 620, height: 280);
            return;
        }
    }

    static async Task RegistrationAsync(Window owner, StudioShell model, ILibraryExchange service, bool restore)
    {
        if (model.Desk.Scanning) { model.Inform(Say("请等待扫描完成或先暂停。", "Finish or pause the current scan.")); return; }
        await model.Desk.LoadSourcesAsync();
        var roots = model.Desk.Sources.Where(r => (r.State == "disconnected") == restore).ToArray();
        if (roots.Length == 0)
        { model.Inform(Say("没有符合条件的来源。", "No eligible sources.")); return; }
        var list = new ComboBox { ItemsSource = roots.Select(r => r.Name + "   ·   " + r.Parent).ToArray(), SelectedIndex = 0 };
        string caption = restore ? Say("恢复来源登记", "Restore a source link") : Say("移除来源登记", "Remove a source link");
        if (!await ShowAsync(owner, caption, Stack(list), Say("核对影响", "Review impact"), 620, 250)) return;
        var review = await service.PreviewLinkAsync(roots[list.SelectedIndex].SourceId, restore, default);
        if (!await AskAsync(owner, caption, review.Directory + "\n\n" +
            Say($"涉及 {review.Files} 份文件、{review.Favorites} 项收藏、{review.Scenes} 份方案。原始文件和选材记录会保留。",
                $"Affects {review.Files} files, {review.Favorites} favorites and {review.Scenes} plans. Files and decisions are preserved."), caption)) return;
        await service.ChangeLinkAsync(review.Ticket, default);
        model.Gallery.Invalidate();
        await model.Desk.LoadSourcesAsync();
        await model.Gallery.ReadPacksAsync();
        await model.NavigateAsync("all");
    }
}
