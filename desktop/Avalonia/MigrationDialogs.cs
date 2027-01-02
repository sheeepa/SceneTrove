using Avalonia.Controls;
using SceneTrove.StudioHost;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static class MigrationDialogs
{
    internal static StackPanel MoveDetails(SceneTrove.ApplicationContracts.MoveReview plan)=>Stack(
        Text(Say($"原件及依赖 {plan.Included:N0} 份，展开约 {plan.ExpandedBytes/1048576d:N1} MiB",
            $"{plan.Included:N0} files including dependencies, {plan.ExpandedBytes/1048576d:N1} MiB extracted")),
        Text(Say($"需重新授权 {plan.Summary.Sources} 个来源，未打包 {plan.Summary.Omitted:N0} 份登记文件。",
            $"Sources to reconnect   {plan.Summary.Sources}     ·     Registered files omitted   {plan.Summary.Omitted:N0}"),true),
        Text(plan.Destination,true),Text("SHA-256   "+plan.ZipSha256,true),
        Text(Say("请和导出回执核对摘要，只恢复可信来源。恢复库沿用原库身份，不能和原库同时写入。原路径不会自动连接，需重新建立索引。",
            "Match the digest to the export receipt. Use trusted archives only. The restored library keeps its identity and cannot share a writer with the original. Reconnect sources and rebuild the index."),true));

    static string Warnings(IEnumerable<string> warnings) => string.Join("\n",warnings.Select(code=>code switch
    {
        "keep_legacy_history"=>Say("保留旧库以查询历史记录。","Keep the old library for earlier history."),
        "rebuild_indexes"=>Say("需要重新建立索引。","Rebuild the indexes."),
        "unavailable_roots"=>Say("部分来源不可用。","Some sources are unavailable."),
        "unselected_sources"=>Say("未批准的来源保持断开。","Unapproved sources stay disconnected."),
        "presets_disabled"=>Say("检查预设已导入，默认停用。","Imported presets start disabled."),
        "paused_as_excluded"=>Say("原暂停目录暂列排除，请手动核对。","Paused folders are excluded pending review."),
        "legacy_only_records"=>Say("部分历史数据只在旧库保留。","Some historical records remain only in the old library."),
        "review_members"=>Say("收藏或选材篮有未核对物件。","Review favorites and basket items."),
        "review_choices"=>Say("方案中有未核对的选择。","Review unresolved plan entries."),
        "review_annotations"=>Say("有备注或组成记录待核对。","Review notes or part classifications."),
        "review_rights"=>Say("部分来源和许可需要复核。","Review provenance and licenses."),
        "review_covers"=>Say("请核对未转入的固定封面。","Review pinned covers that did not transfer."),
        "review_presets"=>Say("有检查预设需要复核。","Review check presets."),
        "pack_rule_review"=>Say("请复查分包规则。","Review pack boundaries."),
        "blocked_assets"=>Say("部分物件无法安全读取。","Some assets could not be read safely."),
        _=>Say("需核对迁移回执。","Review the migration receipt.")+" "+code
    }));

    public static async Task<string?> RunAsync(Window owner,string? account,Func<Task>? verify=null,Action? completed=null)
    {
        var select=new ComboBox {ItemsSource=new[]{Say("迁移已关闭的 beta.15 资料库或备份","Import a closed beta.15 library or backup"),
            Say("从本版备份恢复到新目录","Restore this edition’s backup to a new directory"),
            Say("从资料库迁移 ZIP 恢复…","Restore a library migration ZIP…")},SelectedIndex=0};
        var text=Text(Say("原库不会改写。先选择库或单次备份，再选择不含 LibraryData 的上级目录。",
            "The original stays intact. Choose a library or one backup, then a destination without LibraryData."),true);
        if(!await ShowAsync(owner,Say("迁移与恢复","Migrate and restore"),Stack(select,text),Say("选择来源","Choose source"),590,295)) return null;
        if(select.SelectedIndex==2)
        {
            if(account==null)throw new SceneTrove.Kernel.ReadFailure("not_available");
            string? file=await FileAsync(owner,Say("打开可信的资料库迁移包","Choose a trusted library archive"),"*.zip");
            if(file==null)return null;
            var parent=await FolderAsync(owner,Say("选择独立恢复位置","Choose a separate recovery location"));
            if(parent==null)return null;
            var restore=new RestoreMove(account,StudioSession.WorkerPath,StudioSession.WorkerDigest);
            var zipPlan=await restore.PreviewAsync(file,parent,default);
            if(!await ShowAsync(owner,Say("核对迁移包","Review migration archive"),MoveDetails(zipPlan),
                Say("恢复到新目录","Restore to a new folder"),680,495))return null;
            if(verify!=null)await verify();
            var recovered=await restore.RestoreAsync(zipPlan,default);
            completed?.Invoke();
            bool selectRecovered=await AskAsync(owner,Say("恢复完成","Restored"),
                Say("资料库和原件副本已分别核验。点“选用此库”后仍需点击打开并重新授权来源。",
                    "The library and file copies were verified separately. Select the library, then open it and review source permissions.")+
                "\n\n"+recovered.LibraryFolder+"\n"+recovered.FilesFolder,Say("选用此库","Select this library"));
            return selectRecovered?recovered.LibraryFolder:null;
        }
        var source=await FolderAsync(owner,Say("选择 LibraryData 或单次备份目录","Choose LibraryData or a backup"));
        if(source==null)return null;
        if(select.SelectedIndex==1)
        {
            var parent=await FolderAsync(owner,Say("选择恢复位置","Choose recovery folder"));
            if(parent==null || !await AskAsync(owner,Say("恢复备份","Restore backup"),
                source+"\n→ "+parent+"\n\n"+Say("只恢复库内记录与缩略图。所有素材来源都需重新授权。",
                    "Restore library records and thumbnails only. Approve all sources again after recovery."),Say("恢复","Restore")))return null;
            if(verify!=null)await verify();
            return (await ManagedSession.RestoreAsync(source,parent,default)).Folder;
        }
        var migration=new MigrateLibrary(StudioSession.WorkerPath,StudioSession.WorkerDigest,new PngEncoder(),StudioSession.ContactSheet);
        var plan=await migration.InspectAsync(source,default);
        var summary=Text(Say($"旧库有 {plan.Assets} 件，收藏 {plan.Favorites} 件，方案 {plan.Scenes} 份。勾选允许重新读取的来源。未勾选的目录保持断开。",
            $"{plan.Assets} items, {plan.Favorites} favorites and {plan.Scenes} plans. Select only sources you wish to link again."));
        var body=Stack(summary,Text(Warnings(plan.Warnings),true));
        var options=plan.Sources.Select(s=>(s.Id,Box:new CheckBox{Content=Text(s.Label+"   "+s.Path),IsEnabled=s.CanLink})).ToArray();
        foreach(var row in options)body.Children.Add(row.Box);
        if(!await ShowAsync(owner,Say("核对旧库","Review library"),body,Say("选择新位置","Choose new location")))return null;
        var destination=await FolderAsync(owner,Say("选择新库位置","Choose a new location"));
        if(destination==null)return null;
        var approved=options.Where(r=>r.Box.IsChecked==true && r.Box.IsEnabled).Select(r=>r.Id).ToArray();
        if(!await AskAsync(owner,Say("确认迁移","Confirm migration"),destination+"\n"+
            Say($"在此创建新库，将重新核对 {approved.Length} 个来源。请保持窗口开启。",$"Create a new library and verify {approved.Length} sources. Keep this window open."),
            Say("开始","Start")))return null;
        if(verify!=null)await verify();
        var result=await migration.ImportAsync(plan.Ticket,destination,approved,default);
        await ShowAsync(owner,Say("迁移结果","Migration result"),Stack(Text(
            Say($"已链接 {result.Linked} 个来源，转入 {result.Favorites} 件收藏、{result.Scenes} 份方案。",
                $"{result.Linked} sources, {result.Favorites} favorites and {result.Scenes} plans.")),Text(result.Receipt),
            Text(Warnings(result.Warnings),true)));
        return result.Folder;
    }
}
