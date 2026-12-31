using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class RelationWindow
{
    private sealed record Compared(AssetReference Asset, string Title, string Detail, RelationPeer? Peer);

    private Control VersionsPanel()
    {
        var search = new TextBox { Text = model.Filter, MaxLength = 256, Name = "PeerFilter",
            PlaceholderText = Say("按文件名或相对路径查找其他版本", "Find another version by name or relative path") };
        void Find() => Run(async ct => { await model.SearchAsync(search.Text ?? "", ct); DrawPage(); });
        search.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Find(); e.Handled = true; } };
        var find = Button(Say("查找", "Find"), Find);
        find.Name = "FindPeer";
        var reset = Button(Say("显示建议", "Suggestions"), () => { search.Text = ""; Find(); });
        var undo = Button(Evidence("undo"), () =>
        {
            if (model.Graph.UndoPeer is { } other) ConfirmLink(other, "undo", model.Root.Name);
        });
        undo.IsVisible = model.Graph.UndoPeer != null;
        var matches = new List<Compared>();
        if (string.IsNullOrWhiteSpace(model.Filter))
            matches.AddRange(model.Graph.History.Where(h => !h.Current).Select(h =>
                new Compared(h.Asset, Say("历史修订 ", "Revision ") + Short(h.Asset.Revision),
                    h.Format + "   " + (h.Bytes == null ? "—" : Size(h.Bytes.Value)), null)));
        foreach (var peer in model.Peers)
        {
            string evidence = Evidence(peer.Link ?? peer.Evidence);
            if (peer.Preferred) evidence += Say("   优先", "   Preferred");
            if (peer.Declined) evidence += Say("   已忽略", "   Dismissed");
            matches.Add(new(peer.File.Asset, peer.File.Name, peer.File.Format + "   " + evidence, peer));
        }

        var detail = new StackPanel { Spacing = 11, Margin = new Thickness(18, 0, 4, 0) };
        detail.Children.Add(Label(Say("当前修订", "Current revision") + "   " + Short(model.Root.Asset.Revision), 16, true));
        detail.Children.Add(Text(Say("选择左侧的历史修订或候选，查看尺寸、材质与引用变化。关联不会改动原文件或已保存方案。",
            "Select a revision or match to inspect dimensions, materials and references. Linking preserves originals and saved plans."), true));
        AppendUses(detail, model.Graph.Uses);
        var list = new ListBox { Name = "PeerRows" };
        list.Classes.Add("peers");
        foreach (var item in matches)
        {
            var label = new StackPanel { Spacing = 3 };
            label.Children.Add(Label(item.Title, 14, true));
            label.Children.Add(Label(item.Detail, 12, color: Muted));
            if (item.Peer != null)
                label.Children.Add(Label(item.Peer.File.RelativePath, 12, color: Muted));
            list.Items.Add(new ListBoxItem { Content = label });
        }
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            var selected = matches[list.SelectedIndex];
            Run(async ct =>
            {
                var result = await model.CompareAsync(selected.Asset, selected.Peer == null, ct);
                detail.Children.Clear();
                ShowComparison(detail, selected, result);
                Tell(Say("只比较修订与引用，已保存的选择保持不变。", "Comparing revisions and references. Saved choices remain unchanged."));
            });
        };
        var left = matches.Count == 0 ? (Control)Text(Say("暂无可见候选。可直接查找另一份文件。", "No matches. Search for another file."), true) : list;
        var comparison = Row("0.9*,1,1.55*", left, new Border { Background = Stroke },
            new ScrollViewer { Content = detail });
        return Section(Row("*,Auto,Auto,Auto", search, find, reset, undo), comparison);
    }

    private void ShowComparison(StackPanel content, Compared selected, ReplacementImpact impact)
    {
        bool historical = selected.Peer == null;
        string left = historical ? selected.Title : Say("原件", "Original");
        string right = historical ? Say("当前修订", "Current") : Say("候选", "Candidate");
        content.Children.Add(Label(Evidence(impact.Relationship), 16, true, Amber));
        if (selected.Peer != null) content.Children.Add(Text(selected.Peer.File.RelativePath, true));
        string widths = "1.05*,*,*,76";
        content.Children.Add(Row(widths, Label(Say("项目", "Field"), 13, true), Label(left, 13, true),
            Label(right, 13, true), Label(Say("结果", "Result"), 13, true)));
        content.Children.Add(Rule());
        foreach (var item in impact.Changes)
        {
            var property = item.Field switch
            {
                "format" => Say("格式", "Format"), "width_mm" => Say("宽度", "Width"),
                "depth_mm" => Say("深度", "Depth"), "height_mm" => Say("高度", "Height"),
                "slots" => Say("材质槽", "Slots"), "slot_names" => Say("材质名称", "Materials"),
                "primary" => Say("文件摘要", "Digest"), "bytes" => Say("文件大小", "Size"), "textures" => Say("贴图", "Textures"),
                "dependencies" => Say("依赖", "References"), _ => item.Field
            };
            string Unit(string? value) => value == null ? "—" : item.Field == "bytes" && long.TryParse(value, out long bytes)
                ? Size(bytes) : item.Field.EndsWith("_mm", StringComparison.Ordinal) ? value + " mm" : value;
            var state = item.State == "unknown" ? Say("待核对", "Unknown") :
                item.State == "changed" ? Say("有变化", "Changed") : Say("相同", "Same");
            content.Children.Add(Row(widths, Label(property, 13, color: Muted), Label(Unit(item.Before), 13),
                Label(Unit(item.After), 13), Label(state, 12, color: item.State switch
                    { "changed" => Amber, "unknown" => Warning, _ => Ready })));
        }
        content.Children.Add(Rule());
        if (selected.Peer is { } peer)
        {
            string[] actions = peer.Link == null ? ["version", "representation", "same", "derived", "decline"] :
                ["prefer", "detach"];
            var choice = new ComboBox { Name = "LinkType", HorizontalAlignment = HorizontalAlignment.Stretch,
                SelectedIndex = -1, PlaceholderText = Say("选择关联方式", "Choose an action"),
                ItemsSource = actions.Select(Evidence).ToArray() };
            var apply = Button(Say("核对并登记", "Review link"), () =>
            {
                if (choice.SelectedIndex >= 0) ConfirmLink(peer.File.Asset, actions[choice.SelectedIndex], peer.File.RelativePath);
            });
            apply.IsEnabled = false;
            choice.SelectionChanged += (_, _) => apply.IsEnabled = choice.SelectedIndex >= 0;
            content.Children.Add(Row("*,Auto", choice, apply));
            if (peer.Evidence == "identical")
                content.Children.Add(Text(peer.SameInputs switch
                {
                    true => Say("主文件与已核实的依赖内容相同。", "The primary files and verified inputs match."),
                    false => Say("主文件相同，但依赖不同。", "Identical primary files have different inputs."),
                    _ => Say("主文件相同，依赖仍待核实。", "Primary files match. Dependencies remain unverified.")
                }, true));
        }
        AppendUses(content, impact.Uses);
        foreach (var consumer in impact.Consumers) content.Children.Add(Text(consumer.RelativePath, true));
        if (impact.Warnings.Contains("incomplete")) content.Children.Add(Text(Problem("incomplete"), true));
        if (impact.Warnings.Contains("host_required")) content.Children.Add(Text(Problem("host_required"), true));
    }

    private static void AppendUses(StackPanel content, RelationUsage[] uses)
    {
        content.Children.Add(Label(Say("已知使用位置", "Known uses"), 14, true));
        foreach (var use in uses)
        {
            var category = use.Kind == "host" ? Say("宿主记录", "Host receipt") :
                use.Chosen ? Say("方案确定项", "Confirmed") : Say("方案备选", "Alternative");
            content.Children.Add(Row("Auto,*", Label(category, 12, color: Muted), Label(use.Label, 13)));
        }
        if (uses.Length == 0) content.Children.Add(Text(Say("尚无已核实的使用记录。", "No verified usage records."), true));
        content.Children.Add(Text(Say("未核实的工程使用情况仍为未知。", "Usage in unverified projects remains unknown."), true));
    }

    private void ConfirmLink(AssetReference peer, string action, string target) => Run(async ct =>
    {
        if (!await AskAsync(this, Evidence(action), model.Root.RelativePath + "\n" + target + "\n\n" +
            Say("确认同件或不同表示后，图库会折叠匹配的表示。单件决定、许可和指定修订仍各自保留。原件和工程保持不变。",
                "Confirming the same work or a representation groups matching entries. Edits, rights and pinned revisions stay separate. Original files and projects stay unchanged."),
            Say("确认", "Confirm"))) { Tell(Say("未更改关联。", "Links unchanged.")); return; }
        ct.ThrowIfCancellationRequested();
        await model.DecideAsync(peer, action, ct);
        DrawPage();
        Tell(Say("已更新关联。", "Relationship updated."));
    });
}
