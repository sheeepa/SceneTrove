using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class RelationWindow
{
    private Control RepairPanel()
    {
        var rows = new StackPanel { Spacing = 14 };
        var heading = Label(Say("为缺失引用选择文件", "Choose replacement files"), 16, true);
        var extension = model.Root.RelativePath.Split('.').Last().ToLowerInvariant();
        if (extension is not ("obj" or "gltf") || model.Broken.Length == 0)
        {
            string explanation = extension is "uasset" or "umap" ? Problem("host_required") :
                model.Broken.Length == 0 ? Problem(model.Graph.Truncated ? "incomplete" : "no_repair") : Problem("advice_only");
            return Section(heading, Stack(Text(explanation, true), Button(Say("查看依赖图", "View graph"), () => OpenPage(0))));
        }
        var hint = Text("", true);
        var plan = new StackPanel { Spacing = 8 };
        var submit = Button("", null, true);
        submit.Name = "PreviewRepair";
        var review = Button(Say("核对处理许可", "Review rights"), () => Run(ReviewRightsAsync));
        review.Name = "ReviewRights";
        void Update()
        {
            var files = model.RequiredFiles();
            var pending = files.Count(f => !f.CanCopy);
            var missing = model.Broken.Count(e => model.Selection(e) == null);
            hint.Text = Say($"需用 {files.Length} 份文件。{missing} 项未选择，{pending} 份许可待核实。",
                $"{files.Length} files required. {missing} selections open, {pending} rights to verify.");
            submit.Content = model.Preview?.Operation == null ? Say("预览修复副本", "Preview repair") :
                Say("生成独立副本", "Create copy");
            submit.IsEnabled = missing == 0 && pending == 0;
            review.IsEnabled = pending > 0;
            if (model.Preview == null) plan.Children.Clear();
        }
        foreach (var edge in model.Broken)
        {
            var owner = model.Nodes[edge.From];
            var headingLine = Row("*,Auto", Label(edge.TargetKey, 14, true),
                Label(Role(edge.Role) + "   " + StateLabel(edge.State), 13, color: Warning));
            var source = Label(Say("引用来自  ", "Referenced by  ") + owner.RelativePath, 12, color: Muted);
            rows.Children.Add(Stack(headingLine, source));
            if (edge.Candidates.Length == 0)
            {
                rows.Children.Add(Text(Problem(edge.State), true));
                rows.Children.Add(Rule());
                continue;
            }
            var options = new List<string> { Say("请选择候选文件", "Select a candidate") };
            foreach (var candidate in edge.Candidates)
            {
                var file = candidate.File;
                string origin = file.Origin ?? Short(file.PackId);
                if (edge.Candidates.Count(c => c.File.RelativePath == file.RelativePath && c.File.Origin == file.Origin) > 1)
                    origin += "  " + Short(file.Asset.AssetId);
                string entry = $"{file.RelativePath}   /   {origin}   ·   {Evidence(candidate.Evidence)}";
                if (!file.CanCopy) entry += Say("   许可待核对", "   Check rights");
                options.Add(entry);
            }
            var combo = new ComboBox
            {
                Name = "Replacement" + rows.Children.Count, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left, ItemsSource = options,
                Foreground = Brush.Parse("#F2F1ED"),
                SelectedIndex = 1 + Array.FindIndex(edge.Candidates, c => c.File.Asset == model.Selection(edge))
            };
            var edit = Button(Say("来源与许可", "Source & license"), () =>
            {
                if (model.Selection(edge) is not { } chosen) return;
                Run(async ct => { await RightsDialogs.EditAsync(this, rights, [chosen]); await model.LoadAsync(ct); DrawPage(); });
            });
            edit.IsEnabled = combo.SelectedIndex > 0;
            combo.SelectionChanged += (_, _) =>
            {
                int i = combo.SelectedIndex - 1;
                if (i >= 0 && (edge.Candidates[i].Evidence == "digest_conflict" || !edge.Candidates[i].File.Online))
                {
                    combo.SelectedIndex = 0;
                    Tell(Problem("candidate_mismatch"), true);
                    return;
                }
                edit.IsEnabled = i >= 0;
                ToolTip.SetTip(combo, i >= 0 ? options[i + 1] : null);
                model.Choose(edge, i >= 0 ? edge.Candidates[i].File.Asset : null);
                Update();
            };
            rows.Children.Add(Row("*,Auto", combo, edit));
            rows.Children.Add(Rule());
        }
        submit.Click += (_, _) => Run(async ct =>
        {
            if (model.Preview?.Operation is not { } operation)
            {
                await model.InspectPlanAsync(ct);
                var result = model.Preview!;
                plan.Children.Clear();
                if (result.Operation == null)
                {
                    foreach (var code in result.Problems) plan.Children.Add(Text(Problem(code), true));
                    Tell(Problem(result.Problems.FirstOrDefault() ?? "unknown"), true);
                }
                else
                {
                    plan.Children.Add(Label(Say("预计写入 RepairCopies", "Planned files in RepairCopies"), 15, true, Amber));
                    foreach (var output in result.Files)
                        plan.Children.Add(Row("*,Auto", Label(output.DestinationKey, 13), Label(Size(output.Bytes), 13, color: Muted)));
                    Tell(Say($"已复核 {result.Files.Length} 份文件，共 {Size(result.Bytes)}。请核对清单后确认。",
                        $"{result.Files.Length} files checked, {Size(result.Bytes)}. Review the list before creating a copy."));
                }
                Update();
                plan.BringIntoView();
                return;
            }
            var count = model.Preview.Files.Length;
            if (!await AskAsync(this, Say("生成修复副本", "Create repair copy"),
                Say($"将 {count} 份文件写入资料库下新的 RepairCopies 目录。保留原文件，完成后可在副本记录中撤回。",
                    $"Create {count} files in a new folder under RepairCopies. Originals stay unchanged. You can withdraw the copy later."),
                    Say("确认生成", "Create copy")))
            {
                Tell(Say("已保留预览，未生成文件。", "Preview retained. No files created."));
                return;
            }
            ct.ThrowIfCancellationRequested();
            var receipt = await model.PublishAsync(operation, ct);
            await model.LoadAsync(ct);
            await model.HistoryAsync(ct);
            page = 3;
            DrawPage();
            Tell(receipt.Verified ? Say("已生成并复核独立副本。", "Copy created and verified.") :
                Problem("repair_conflict"), !receipt.Verified);
        });
        rows.Children.Add(plan);
        Update();
        return Section(heading, new ScrollViewer { Content = rows }, Row("*,Auto,Auto", hint, review, submit));
    }

    private async Task ReviewRightsAsync(CancellationToken ct)
    {
        var pending = model.RequiredFiles().Where(f => !f.CanCopy).ToArray();
        if (pending.Length == 0) return;
        var list = new StackPanel { Spacing = 9 };
        list.Children.Add(Text(Say("只为以下文件登记相同的处理许可。许可或来源不同时，请在依赖图中逐件核对。",
            "Apply shared terms only to these files. For different licenses or sources, review each file in the graph.")));
        foreach (var file in pending)
            list.Children.Add(Text(file.RelativePath + "   /   " + (file.Origin ?? Short(file.PackId)), true));
        if (await ShowAsync(this, Say("核对待处理文件", "Review required files"), list, Say("核对许可", "Review terms")))
        {
            await RightsDialogs.EditAsync(this, rights, pending.Select(f => f.Asset).ToArray());
            await model.LoadAsync(ct);
            DrawPage();
        }
        else Tell(Say("未更改许可。", "Rights unchanged."));
    }

    private Control ReceiptPanel()
    {
        var body = new StackPanel { Spacing = 14 };
        if (model.Receipts.Length == 0)
            body.Children.Add(Text(Say("这次修订没有可核实的副本记录。", "No available copies for this revision."), true));
        foreach (var receipt in model.Receipts)
        {
            var info = Label(Say($"{receipt.Files.Length} 份文件", $"{receipt.Files.Length} files") +
                $"    {Size(receipt.Files.Sum(f => f.Bytes))}    /    {Short(receipt.Operation)}", 14, true);
            bool restore = receipt.State == "held";
            bool verify = receipt.State is "interrupted" or "unchecked";
            var action = verify ? Say("重新核对", "Reconcile") : restore ? Say("恢复副本", "Restore copy") :
                Say("撤回副本", "Withdraw copy");
            var button = Button(action, () => Run(async ct =>
            {
                string body = verify ? Say("仅核对已有文件和回执，不重复生成。", "Check existing files and receipts without creating another copy.") :
                    restore ? Say("将已核实的副本移回原输出位置。如目标被占用，将停止恢复。",
                        "Move the verified copy to its original output location. An occupied destination stops recovery.") :
                    Say("把本次副本移入保留区。已有变更或新增文件时会停止撤回。",
                        "Move this copy into retained storage. Changes or extra files stop withdrawal.");
                if (!await AskAsync(this, action, body + "\n\n" + info.Text, action))
                { Tell(Say("未移动文件。", "No files moved.")); return; }
                var result = verify ? await model.PublishAsync(receipt.Operation, ct) :
                    await model.MoveCopyAsync(receipt.Operation, restore, ct);
                await model.HistoryAsync(ct);
                DrawPage();
                Tell(StateLabel(result.State), !result.Verified);
            }));
            button.IsEnabled = verify || receipt.Verified;
            body.Children.Add(Row("*,Auto,Auto", info,
                Label(StateLabel(receipt.State), 13, true, receipt.Verified ? Ready : Warning), button));
            if (receipt.Directory != null)
                body.Children.Add(new SelectableTextBlock { Text = receipt.Directory, TextWrapping = TextWrapping.Wrap,
                    FontSize = 13, Foreground = Muted });
            if (receipt.State == "conflict") body.Children.Add(Text(Problem("repair_conflict"), true));
            if (receipt.State == "interrupted") body.Children.Add(Text(Problem("interrupted"), true));
            body.Children.Add(Rule());
        }
        return Section(Label(Say("当前修订的修复记录", "Repair copies for this revision"), 16, true),
            new ScrollViewer { Content = body });
    }
}
