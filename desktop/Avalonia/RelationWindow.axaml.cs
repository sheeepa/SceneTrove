using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class RelationWindow : Window
{
    private readonly RelationViewModel model;
    private readonly IAssetRights rights;
    private readonly Button[] tabs;
    private CancellationTokenSource? running;
    private bool closeRequested;
    private int page;
    private static readonly IBrush Amber = Brush.Parse("#F5C276");
    private static readonly IBrush Muted = Brush.Parse("#AFAFB3");
    private static readonly IBrush Ready = Brush.Parse("#92CBB0");
    private static readonly IBrush Warning = Brush.Parse("#FFC08F");
    private static readonly IBrush Stroke = Brush.Parse("#3E3E41");

    public RelationWindow(IRelationshipAccess relations, IAssetRights rights, AssetReference asset)
    {
        this.rights = rights;
        model = new(relations, asset);
        InitializeComponent();
        DataContext = model;
        Title = Say("资产关系和修复副本", "Asset relationships and repair copies");
        tabs = [GraphTab, RepairTab, VersionsTab, ReceiptsTab];
        GraphTab.Content = Say("依赖图", "Dependencies");
        RepairTab.Content = Say("修复断链", "Repair links");
        VersionsTab.Content = Say("版本与比较", "Versions & matches");
        ReceiptsTab.Content = Say("副本记录", "Copies");
        RefreshButton.Content = Say("刷新", "Refresh");
        StopButton.Content = Say("取消", "Cancel");
        DoneButton.Content = Say("关闭", "Close");
        Opened += (_, _) => Reload();
        SizeChanged += (_, args) =>
        {
            if (page == 0 && model.Current != null && running == null &&
                (args.PreviousSize.Height < 620) != (args.NewSize.Height < 620))
                PanelHost.Content = GraphPanel();
        };
        Closing += (_, args) =>
        {
            if (running == null) return;
            args.Cancel = true;
            closeRequested = true;
            running.Cancel();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (running != null) running.Cancel();
                else Close();
                e.Handled = true;
            }
            if (e.Key == Key.F5 && running == null) { Reload(); e.Handled = true; }
        };
    }

    private void Refresh(object? sender, RoutedEventArgs e) => Reload();
    private void CancelWork(object? sender, RoutedEventArgs e) => running?.Cancel();
    private void Dismiss(object? sender, RoutedEventArgs e) => Close();
    private void SelectPage(object? sender, RoutedEventArgs e)
    {
        if (sender is Button button) OpenPage(Array.IndexOf(tabs, button));
    }

    private void OpenPage(int selected)
    {
        if (running != null || selected < 0 || model.Current == null) return;
        page = selected;
        if (selected == 3) Run(async token => { await model.HistoryAsync(token); DrawPage(); });
        else DrawPage();
    }

    private void Reload() => Run(async token =>
    {
        await model.LoadAsync(token);
        if (page == 3) await model.HistoryAsync(token);
        DrawPage();
    });

    private void DrawPage()
    {
        for (int i = 0; i < tabs.Length; i++) tabs[i].Classes.Set("active", i == page);
        RepairTab.Content = Say("修复断链", "Repair links") + (model.Broken.Length == 0 ? "" : $"  {model.Broken.Length}");
        PanelHost.Content = page switch
        {
            1 => RepairPanel(), 2 => VersionsPanel(), 3 => ReceiptPanel(), _ => GraphPanel()
        };
        if (model.Graph.Truncated)
            Tell(Say("有未核实或未展开的关系，请重新核对来源。", "Some relationships were omitted. Review source access."), true);
        else Tell(page switch
        {
            0 => Say("选择相邻文件，可以继续查看该文件引用了什么、被谁使用。",
                "Select a connected file to inspect its own references and consumers."),
            1 => Say("修复只生成独立副本，保留原文件与原引用。", "Repairs create independent copies. Originals stay unchanged."),
            2 => Say("场景方案固定已选修订。未核实的工程使用情况仍为未知。",
                "Plans keep their selected revisions. Usage in unverified projects remains unknown."),
            _ => Say("撤回只将本次副本移入保留区。", "Withdrawal moves this copy into retained storage.")
        });
    }

    private void Tell(string message, bool problem = false)
    {
        model.Notice = message;
        Feedback.Foreground = problem ? Warning : Muted;
    }

    private async void Run(Func<CancellationToken, Task> action)
    {
        if (running != null) return;
        using var request = running = new();
        Navigation.IsEnabled = PanelHost.IsEnabled = RefreshButton.IsEnabled = false;
        StopButton.IsVisible = true;
        Tell(Say("正在核对本次请求…", "Checking the request…"));
        try { await action(request.Token); }
        catch (OperationCanceledException)
        {
            Tell(Say("已取消等待。若已确认写出，请核对副本记录。", "Cancelled. Review copies if publication was confirmed."), true);
        }
        catch (Exception ex)
        {
            var code = ex is ReadFailure failure ? failure.Code : "unknown";
            if (code is "not_available" or "stale_snapshot" or "offline" or "unknown")
            {
                PanelHost.Content = null;
                model.Clear();
            }
            Tell(Problem(code), true);
        }
        finally
        {
            StopButton.IsVisible = false;
            RefreshButton.IsEnabled = true;
            Navigation.IsEnabled = PanelHost.IsEnabled = model.Current != null;
            running = null;
            if (closeRequested) Close();
        }
    }

    private static TextBlock Label(string value, double size = 14, bool bold = false, IBrush? color = null)
    {
        var label = new TextBlock
        {
            Text = value, FontSize = size, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        };
        if (color != null) label.Foreground = color;
        ToolTip.SetTip(label, value);
        return label;
    }

    private static Grid Row(string columns, params Control[] cells)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 10 };
        for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); row.Children.Add(cells[i]); }
        return row;
    }

    private static Grid Section(Control top, Control body, Control? bottom = null)
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(20, 16), RowSpacing = 14 };
        grid.Children.Add(top);
        Grid.SetRow(body, 1);
        grid.Children.Add(body);
        if (bottom != null) { Grid.SetRow(bottom, 2); grid.Children.Add(bottom); }
        return grid;
    }

    private static Border Rule() => new() { Height = 1, Background = Stroke };
    private static string Size(long bytes) => bytes < 1024 ? $"{bytes} B" :
        bytes < 1048576 ? $"{bytes / 1024d:N1} KiB" : $"{bytes / 1048576d:N2} MiB";
    private static string Short(string value) => value.Length <= 8 ? value : value[..8];
}
