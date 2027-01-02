using Avalonia.Controls;
using Avalonia.Media;
using SceneTrove.Contracts;
using SceneTrove.ApplicationContracts;
using SceneTrove.Presentation;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed partial class LibraryDialogs(Window owner, StudioShell model)
{
    Workspace Desk => model.Desk;
    StudioLabels L => model.L;

    public async Task LinkAsync()
    {
        if (Desk.Scanning) { model.Inform(Say("请等待扫描完成或先暂停。", "Wait for this scan or pause it.")); return; }
        var path = await FolderAsync(owner, L.Link);
        if (path == null) return;
        await model.LinkAsync(path, preview =>
            AskAsync(owner, L.Link, path + "\n\n" + Say(
                $"发现 {preview.Nested} 个嵌套目录，{preview.Descriptors} 份工程描述。确认后只在该目录范围内发现资产包，原始文件留在原位。",
                $"Found {preview.Nested} nested roots and {preview.Descriptors} project descriptors. Discover packs within this folder and leave files in place."), L.Link));
    }

    public async Task RefreshAsync()
    {
        if (!Desk.Online) await Desk.ConnectAsync();
        else await Desk.RefreshAsync(false);
        await Desk.LoadSourcesAsync();
        await Desk.LoadTreeAsync();
        await model.Gallery.ReadPacksAsync();
    }

    public async Task TasksAsync()
    {
        await Desk.LoadSourcesAsync();
        var items = Desk.Sources;
        SourceItem? selected = null;
        string? action = null;
        Func<Task>? command=null;
        var body=Stack();
        void Choose(Func<Task> run)
        {
            command=run;
            (TopLevel.GetTopLevel(body) as Window)?.Close(true);
        }
        body.Children.Add(await WorkControlsAsync(Choose));
        if(items.Length==0)body.Children.Add(Button(L.Link,()=>Choose(LinkAsync)));
        else body.Children.Add(Text(Say("选择来源以重新扫描、暂停或解除链接。", "Choose a source to scan, pause or unlink."),true));
        foreach (var item in items)
        {
            var card = Stack(Text(item.Name), Text(item.Parent, true));
            var active = item.State == "active";
            string state = item.State=="offline"?Say("来源离线 · 可查缓存，取回需重连","Offline · browse cached records, reconnect for originals"):
                !active ? Say("已断开", "Disconnected") : item.CanContinue ? Say("待继续", "Paused") :
                item.Phase == "complete" ? Say("已完成", "Ready") : Say("处理中", "In progress");
            card.Children.Add(Text(state + "     " + Say($"{item.Files} 份文件，{item.PackCount} 包", $"{item.Files} files, {item.PackCount} packs")));
            var buttons = new WrapPanel();
            void Add(string title, string key)
            {
                var b = Button(title);
                b.Margin = new(0, 0, 7, 6);
                b.Click += (_, _) =>
                {
                    selected = item;
                    action = key;
                    (TopLevel.GetTopLevel(b) as Window)?.Close(true);
                };
                buttons.Children.Add(b);
            }
            if (Desk.Scanning)
            {
                if (Desk.ScanSource == item.SourceId) Add(L.Pause,"pause");
            }
            else
            {
                if (active)
                {
                    Add(item.CanContinue ? L.Resume : Say("重新扫描", "Rescan"),"scan");
                    if (item.Phase is "paused" or "failed" or "ready") Add(L.Cancel,"cancel");
                    Add(L.Group,"packs");
                }
                if (item.State=="offline") Add(Say("撤销离线访问","Revoke offline access"),"revoke");
                Add(active ? Say("解除链接", "Unlink") : Say("重新链接", "Reconnect"),"toggle");
            }
            card.Children.Add(buttons);
            body.Children.Add(card);
        }
        await ShowAsync(owner, L.Task, body, width: 720, height: 725);
        if(command!=null){await command();return;}
        if (selected == null) return;
        switch (action)
        {
            case "pause": Desk.PauseScan(); return;
            case "cancel" when model.Jobs!=null:
                if (await AskAsync(owner,L.Cancel,Say("取消本次扫描并丢弃未发布的检查点。原件和已发布的物件不会被删除。",
                    "Cancel the scan and discard unpublished checkpoints. Keep original files and published items."),L.OK))
                    await model.Jobs.AbandonScanAsync(selected.SourceId,selected.Revision,default);
                await Desk.LoadSourcesAsync();
                break;
            case "scan": await Desk.ResumeSourceAsync(selected); break;
            case "packs": await ManageAsync(selected); return;
            case "revoke":
            case "toggle":
                bool active = action=="revoke" || selected.State == "active";
                if (!await AskAsync(owner, selected.Name, active ?
                    Say($"解除将停止此来源的任务，撤销 {selected.PackCount} 个包的访问。已保存的选择与原件会保留，之后可单独链接子目录。",
                        $"Stop work and revoke access to {selected.PackCount} packs. Selections and files remain. You can link a child folder separately.") :
                    Say("复核目录身份并恢复原链接。", "Verify the source and restore the original link."), L.OK)) return;
                await Desk.SetSourceAsync(selected, !active);
                model.Gallery.Invalidate();
                await model.NavigateAsync("all");
                break;
        }
        await model.Gallery.ReadPacksAsync();
    }

    public async Task BackupAsync()
    {
        if (Desk.Backups is {} api)
        {
            var policy=api.Status();
            var target=new ComboBox { ItemsSource=new[] { Say("在本库立即备份","Back up inside this library"),
                Say("备份到其他位置…","Back up elsewhere…"),Say("修改自动备份设置","Change automatic backups") },SelectedIndex=0 };
            var keep=new ComboBox { ItemsSource=Enumerable.Range(0,91).Select(n=>n==0 ? Say("关闭自动备份","Turn off automatic backups") :
                Say($"保留最近 {n} 份自动备份",$"Keep {n} daily backups")).ToArray(),SelectedIndex=policy.Keep,IsEnabled=false };
            target.SelectionChanged+=(_,_)=>keep.IsEnabled=target.SelectedIndex==2;
            var panel=Stack(Text(Say("备份管理记录、手选封面和迁移回执。请另存原始素材。还原到独立目录后需重新授权。",
                "Includes catalog records, custom covers and migration receipts. Keep originals separately. Restore to a new location and grant access again.")),
                Text(Say("最近自动备份   ","Last automatic backup   ")+(policy.LastDay??"—")),target,keep,
                Text(Say("每日首次变更后自动备份到 Backups / Daily。轮换只处理核验通过的自动备份，手动备份独立保留。",
                    "Daily backups run after the first change in Backups / Daily. Only verified automatic backups rotate. Manual backups are separate."),true));
            if(policy.Warning!=null) panel.Children.Add(Text(policy.Warning=="retained_unverified"?
                Say("发现改动或占用，已跳过旧副本。","A changed or busy copy was kept.") :
                Say("上次自动备份失败，请检查磁盘可用空间和库目录。","The last automatic backup failed. Check free space and library access.")));
            if (!await ShowAsync(owner,L.Backup,panel,L.OK,580,470,()=>target.SelectedIndex>=0 && keep.SelectedIndex>=0)) return;
            if (target.SelectedIndex==2)
            {
                if(keep.SelectedIndex<policy.Keep && !await AskAsync(owner,L.Backup,
                    keep.SelectedIndex==0?Say("停止每日备份，保留所有旧备份。","Stop daily backups and keep existing copies."):
                    Say("下次自动备份核验通过后，将按新数量轮换旧的自动备份。","The next verified daily backup will rotate older automatic copies to the new limit."),L.OK)) return;
                await api.SetRetentionAsync(keep.SelectedIndex,Guid.NewGuid().ToString("N"),default);
                model.Inform(Say("已保存本库的备份设置","Backup settings saved for this library"));
                return;
            }
            string? parent=null;
            if (target.SelectedIndex==1)
            {
                parent=await FolderAsync(owner,Say("选择独立备份位置","Choose a separate backup location"));
                if(parent==null) return;
            }
            await Desk.BackupAsync(parent);
            model.Inform(Desk.Status);
            return;
        }
        if (await AskAsync(owner, L.Backup, Say("在当前资料库的 Backups 目录创建一致备份。原始素材需要单独备份。",
            "Create a consistent backup in the library’s Backups folder. Back up original assets separately."), L.OK))
        {
            await Desk.BackupAsync();
            model.Inform(Desk.Status);
        }
    }

    public async Task PacksAsync()
    {
        var active = Desk.Sources.Where(s => s.State == "active").ToArray();
        if (active.Length == 1) await ManageAsync(active.Single());
        else await TasksAsync();
    }

    async Task ManageAsync(SourceItem source)
    {
        var settings = await Desk.ReadPackSettingsAsync(source.SourceId);
        var packs = (await Desk.ReadPacksAsync()).Items.Where(p => p.SourceId == source.SourceId).ToArray();
        var changes = new List<(string Title, string Key, string[] Paths)>();
        var roots = packs.Select(x => x.Path).ToArray();
        void Add(string key,string[]? paths = null)
        {
            var rule=WorkspaceAction.Find(key);
            if (paths is not { Length: 0 }) changes.Add((Say(rule.Chinese,rule.English),key,paths ?? [""]));
        }
        Add(settings.Watch?"manual":"watch");
        Add("rename",roots);
        Add("split",settings.Folders);
        if(packs.Length>=2)Add("merge",roots);
        Add("exclude",settings.Folders);
        Add("restore",settings.Rules.Where(r=>r.Action=="exclude").Select(r=>r.Path).ToArray());
        Add("pause",packs.Where(p=>!p.Paused).Select(p=>p.Path).ToArray());
        Add("resume",packs.Where(p=>p.Paused).Select(p=>p.Path).ToArray());
        Add("hide",packs.Where(p=>!p.Hidden).Select(p=>p.Path).ToArray());
        Add("show",packs.Where(p=>p.Hidden).Select(p=>p.Path).ToArray());
        Add("single");
        Add("automatic");
        if(settings.CanUndo)Add("undo");
        var option = new ComboBox { ItemsSource = changes.Select(c => c.Title).ToArray(), SelectedIndex = 0 };
        var from = new ComboBox();
        var to = new ComboBox { ItemsSource = roots, SelectedIndex = 0 };
        var name = new TextBox { PlaceholderText = Say("新的显示名", "New display name"), MaxLength = 80 };
        void Change()
        {
            if (option.SelectedIndex < 0) return;
            var row = changes[option.SelectedIndex];
            from.ItemsSource = row.Paths.Select(p => p.Length == 0 ? source.Name : p).ToArray();
            from.SelectedIndex = 0;
            from.IsVisible = row.Key is not ("manual" or "watch" or "automatic" or "single" or "undo");
            name.IsVisible = row.Key == "rename";
            to.IsVisible = row.Key == "merge";
        }
        option.SelectionChanged += (_, _) => Change();
        Change();
        var basis=Text("",true);
        void Explain()
        {
            var pack=packs.FirstOrDefault(p=>p.Path==from.SelectedItem?.ToString() ||
                p.Path=="" && from.SelectedItem?.ToString()==source.Name);
            basis.Text=from.IsVisible ? pack?.Layout switch
            {
                "ue_sections"=>Say("分包依据：同级多个目录各有网格与材质或贴图。","Peer folders each contain mesh and surface assets."),
                "model_variants"=>Say("分包依据：不同格式目录中有同名模型，并含贴图目录。","Matching model names across format folders with textures."),
                "manual"=>Say("分包依据：已保存的人工设置。","Saved manual settings."),
                "ue_project"=>Say("分包依据：工程或插件描述文件。","Project or plugin descriptor."),
                "model"=>Say("分包依据：模型所在目录。","Model folder."),
                "content"=>Say("分包依据：Content 的上级目录。","Parent of Content."),
                "folder"=>Say("分包依据：来源下的一级目录或根目录。","First folder or source root."),
                _=>""
            }:"";
        }
        from.SelectionChanged+=(_,_)=>Explain();
        option.SelectionChanged+=(_,_)=>Explain();
        Explain();
        if (!await ShowAsync(owner, L.Group, Stack(Text(source.Name), option, from, name, to,basis),
                Say("预览影响", "Review impact"), height: 478) || option.SelectedIndex < 0 || from.SelectedIndex < 0) return;
        var chosen = changes[option.SelectedIndex];
        var value = chosen.Key switch { "rename" => name.Text?.Trim(), "merge" => roots[to.SelectedIndex], _ => "" };
        var command = Workspace.PackEdit(settings, chosen.Key, chosen.Paths[from.SelectedIndex], value ?? "");
        var impact = await Desk.PreviewPacksAsync(command);
        if (!await AskAsync(owner, chosen.Title, command.Path + "   " + command.Value + "\n" +
            Say($"资产包 {impact.Before} → {impact.After}。影响 {impact.Affected} 件物件、{impact.Plans} 个方案。只调整管理记录，原件保留。",
                $"Packs {impact.Before} → {impact.After}. Affects {impact.Affected} assets and {impact.Plans} plans. Originals remain untouched."), L.Apply)) return;
        await Desk.ApplyPacksAsync(command);
        await model.NavigateAsync("packs");
    }

    public async Task PictureAsync(bool similar,Func<Task<byte[]>>? supplied=null)
    {
        if (!Desk.SupportsPictures || (await Desk.ModelStatus()).IndexRev==null) throw new CoreError("ProviderUnavailable",
            Say("请先在离线模型中启用图文检索并完成索引。", "Enable offline models and build an index first."));
        var current = similar ? Desk.Detail?.Item : null;
        byte[]? bytes = null;
        if(supplied!=null)
        {
            if(similar)throw new SceneTrove.Kernel.ReadFailure("invalid_input");
            bytes=await supplied();
        }
        else if (!similar)
        {
            var picked = await owner.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = model.L.Picture, AllowMultiple = false, FileTypeFilter =
                [new Avalonia.Platform.Storage.FilePickerFileType("PNG / JPEG") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }]
            });
            if (picked.Count == 0) return;
            using var file = picked.Single();
            await using var input = await file.OpenReadAsync();
            if (!input.CanSeek || input.Length is 0 or > 8 * 1024 * 1024) throw new CoreError("InvalidInput",
                Say("单张图片不可超过 8 MiB。", "Choose an image up to 8 MiB."));
            bytes = new byte[(int)input.Length];
            await input.ReadExactlyAsync(bytes);
        }
        var modifier = similar ? "" : model.Gallery.Query.Trim();
        var filter = Desk.Filter with { Mode="fast", Without="", Reference=null };
        await Desk.FindPictureAsync(filter,current,bytes,modifier.Length > 0 ? "combined" : "similar",modifier,default);
    }

    public async Task PresetsAsync()
    {
        var list = await Desk.ValidatorsAsync();
        var menu = new List<string> { Say("导入 JSON 或旧版预设…", "Import JSON or earlier preset…") };
        foreach (var e in list)
        {
            menu.Add(e.Id + "  ·  " + (e.Enabled ? Say("停用","Disable") : Say("启用","Enable")));
            menu.Add(e.Id + "  ·  " + Say("移除","Remove"));
        }
        var action = new ComboBox { ItemsSource = menu, SelectedIndex = 0 };
        if (!await ShowAsync(owner, L.Inspect, Stack(Text(Say("检查预设只比较数值，不运行外部代码。",
            "Presets compare readings without running external code.")),action),L.OK,height: 250)) return;
        int choice = action.SelectedIndex;
        if (choice > 0)
        {
            var e = list[(choice - 1) / 2];
            await Desk.SetExtensionAsync(e.Id,e.Generation,choice % 2 == 0 ? "remove" : e.Enabled ? "disable" : "enable");
        }
        else if (choice == 0 && await FileAsync(owner,L.Inspect,"*.json","*.stcheck") is {} path)
        {
            var item = await Desk.PreviewExtensionAsync(path);
            var label = $"{item.Id}   v{item.Version}\n{item.Publisher}\n" +
                string.Join("\n",item.Rules.Select(r => $"{Workspace.Measurement(r.Field)}   {r.Low} – {r.High}"));
            if (!await AskAsync(owner,L.Inspect,label,L.OK)) return;
            var existing = list.SingleOrDefault(e => e.Id == item.Id);
            await Desk.SetExtensionAsync(item.Id,existing?.Generation ?? "0","install",path,item.Digest);
        }
    }

    public async Task ValidateAsync()
    {
        if (Desk.Detail?.Item is not {} item) return;
        var enabled = (await Desk.ValidatorsAsync()).Where(v => v.Enabled).ToArray();
        if (enabled.Length == 0) { await PresetsAsync(); return; }
        var body = Stack(Text(item.Name));
        foreach (var entry in enabled)
        {
            var result = await Desk.ValidateAsync(entry,item,Guid.NewGuid().ToString("N"));
            body.Children.Add(Text(entry.Id));
            foreach (var row in result.Notes)
                body.Children.Add(Text($"{Workspace.Measurement(row.Field)}   {row.Value?.ToString() ?? "—"}    {Workspace.ReadingStatus(row.Status)}    [{row.Low}, {row.High}]", true));
        }
        await ShowAsync(owner,L.Inspect,body);
    }
}
