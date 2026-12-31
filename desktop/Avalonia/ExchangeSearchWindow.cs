using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

// The dialog owns its approved sessions. No library is attached just by opening the dialog.
internal sealed partial class ExchangeSearchWindow : Window
{
    const int PageSize = 16;
    const int ImageLimit = 8 * 1024 * 1024;
    static readonly string[] Modes = ["name", "fast", "deep"];
    static readonly string?[] Kinds = [null, "staticMesh", "blueprint", "model", "image"];
    static readonly IBrush Rail = Brush.Parse("#232325");
    static readonly IBrush Panel = Brush.Parse("#272729");
    static readonly IBrush Divider = Brush.Parse("#3E3E41");
    static readonly IBrush Muted = Brush.Parse("#AFAFB3");
    static readonly IBrush Amber = Brush.Parse("#F5C276");
    static readonly IBrush Warning = Brush.Parse("#FFC08F");

    readonly ILibraryExchange service;
    readonly TextBox query = new() { Name = "CrossQuery", MaxLength = 512 };
    readonly TextBox without = new() { Name = "CrossWithout", MaxLength = 512 };
    readonly TextBox widthLimit = new() { Name="CrossWidth",MaxLength=10 };
    readonly TextBox fileFormat = new() { Name="CrossFormat",MaxLength=16 };
    readonly ComboBox mainColor = new() { Name="CrossColor", HorizontalAlignment=HorizontalAlignment.Stretch };
    readonly TextBox height = new() { Name = "CrossHeight", MaxLength = 10 };
    readonly ComboBox mode = new() { Name = "CrossMode", MinWidth = 128 };
    readonly ComboBox kind = new() { Name = "CrossKind", HorizontalAlignment = HorizontalAlignment.Stretch };
    readonly CheckBox copies = new() { Name = "CrossCopies" };
    readonly CheckBox noParts = new() { Name = "CrossNoParts" };
    readonly CheckBox current = new() { Name = "CrossCurrent" };
    readonly Button find = Action("CrossFind", Say("查找", "Search"), "primary");
    readonly Button stop = Action("CrossStop", Say("取消", "Cancel"));
    readonly Button add = Action("CrossAdd", Say("添加资料库…", "Add library…"));
    readonly Button picture = Action("CrossPicture", Say("参考图…", "Reference…"));
    readonly Button remove = Action("CrossRemovePicture", Say("移除图片", "Remove image"), "flat");
    readonly Button previous = Action("CrossPrevious", Say("上一页", "Previous"));
    readonly Button next = Action("CrossNext", Say("下一页", "Next"));
    readonly TextBlock filename = Line("", 13, Amber);
    readonly TextBlock status = new() { Name = "CrossStatus", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
    readonly TextBlock warning = new() { Name = "CrossWarning", TextWrapping = TextWrapping.Wrap,
        Foreground = Warning, FontSize = 13, IsVisible = false };
    readonly TextBlock pageNumber = Line("", 13, Muted);
    readonly StackPanel scopeList = new() { Name = "CrossScopes", Spacing = 6 };
    readonly StackPanel results = new() { Name = "CrossResults" };
    readonly ScrollViewer viewport = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    readonly ProgressBar progress = new() { Height = 2, IsIndeterminate = true, IsVisible = false, Foreground = Amber };
    readonly CancellationTokenSource lifetime = new();
    CancellationTokenSource? running;
    byte[]? image;
    bool closed;
    bool selecting;

    internal bool IsSearching => running != null;
    internal LibraryHit[] VisibleHits { get; private set; } = [];

    internal ExchangeSearchWindow(ILibraryExchange service, params LibraryGrant[] grants)
    {
        this.service = service;
        Title = Say("跨库查找", "Search across libraries");
        Width = 1060;
        Height = 710;
        MinWidth = 810;
        MinHeight = 465;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        current.Content = Say("同时查找当前库", "Include current library");
        copies.Content=Say("展开同一原件的副本","Show each original reference");
        ToolTip.SetTip(copies,Say("仅折叠确认指向同一原件的可见结果。展开后单独选择资料库。",
            "Only visible references to the same physical file are grouped. Expand to choose a library."));
        noParts.Content = Say("排除部件", "Exclude parts");
        ToolTip.SetTip(noParts, Say("只显示已确认的整件与成组物件。", "Keep confirmed whole objects and groups."));
        widthLimit.PlaceholderText=Say("不限宽度","Any width");
        fileFormat.PlaceholderText=Say("例如 GLB、PNG","e.g. GLB or PNG");
        AutomationProperties.SetName(widthLimit,Say("最大宽度 · 毫米","Maximum width in millimetres"));
        AutomationProperties.SetName(fileFormat,Say("文件格式","File format"));
        AutomationProperties.SetName(mainColor,Say("主色","Main color"));
        mainColor.ItemsSource=new[]{Say("不限主色","Any color")}
            .Concat(StudioWindow.ColorFamilies.Select(id=>SceneTrove.Presentation.AttributeLabels.Label(id))).ToArray();
        mainColor.SelectedIndex=0;
        height.PlaceholderText = Say("不限高度", "Any height");
        mode.ItemsSource = new[] { Say("名称与目录", "Name & path"), Say("智能", "Smart"), Say("深度", "Deep") };
        mode.SelectedIndex = 0;
        kind.ItemsSource = Kinds.Select(KindName).ToArray();
        kind.SelectedIndex = 0;
        AutomationProperties.SetName(mode, Say("检索模式", "Search mode"));
        AutomationProperties.SetName(kind, Say("物件类型", "Asset type"));
        AutomationProperties.SetName(query, Say("查找物件", "Find assets"));
        AutomationProperties.SetName(without, Say("排除描述", "Description to exclude"));
        AutomationProperties.SetName(height, Say("最高毫米数", "Maximum height in millimetres"));
        ToolTip.SetTip(picture, Say("选择本机 PNG 或 JPEG，最大 8 MiB。", "Choose a local PNG or JPEG up to 8 MiB."));
        find.Click += async (_, _) => await SearchAsync();
        stop.Click += (_, _) => CancelSearch();
        next.Click += async (_, _) => await TurnAsync(true);
        previous.Click += async (_, _) => await TurnAsync(false);
        add.Click += async (_, _) => await AddLibraryAsync();
        picture.Click += async (_, _) => await PickPictureAsync();
        remove.Click += (_, _) => ClearReference();
        foreach (var field in new[] { query, without, height, widthLimit, fileFormat })
        {
            field.PropertyChanged += (_, change) => { if (change.Property == TextBox.TextProperty) Changed(); };
            field.KeyDown += async (_, e) =>
            {
                if (e.Key != Key.Enter || e.Handled || !find.IsEnabled) return;
                e.Handled = true;
                await SearchAsync();
            };
        }
        current.IsCheckedChanged += (_, _) => Changed();
        copies.IsCheckedChanged += (_, _) => Changed();
        noParts.IsCheckedChanged += (_, _) => Changed();
        mainColor.SelectionChanged+=(_,_)=>Changed();
        kind.SelectionChanged += (_, _) => Changed();
        mode.SelectionChanged += (_, _) => Changed();
        Content = BuildLayout();
        foreach (var grant in grants) Remember(grant);
        BuildScopes();
        Changed();
        KeyDown += (_, e) =>
        {
            if (e.Handled || mode.IsDropDownOpen || kind.IsDropDownOpen || mainColor.IsDropDownOpen) return;
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (IsSearching) CancelSearch();
                else Close();
            }
            else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
            {
                e.Handled = true;
                query.Focus();
                query.SelectAll();
            }
        };
        Opened += (_, _) => { if (grants.Length == 0) add.Focus(); else query.Focus(); };
        Closed += (_, _) => EndSession();
    }

    static TextBlock Line(string value, double size = 14, IBrush? color = null)
    {
        var label = new TextBlock { Text = value, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center };
        if (color != null) label.Foreground = color;
        if (value.Length > 0) ToolTip.SetTip(label, value);
        return label;
    }

    static TextBlock Hint(string value) => new()
    {
        Text = value, FontSize = 12, LineHeight = 18, Foreground = Muted, TextWrapping = TextWrapping.Wrap
    };

    static Button Action(string name, string title, string? style = null)
    {
        var button = new Button { Name = name, Content = title };
        if (style != null) button.Classes.Add(style);
        return button;
    }

    static Grid Row(string columns, params Control[] contents)
    {
        var result = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), ColumnSpacing = 8 };
        for (int i = 0; i < contents.Length; i++)
        {
            Grid.SetColumn(contents[i],i);
            result.Children.Add(contents[i]);
        }
        return result;
    }

    static Grid Sections(string rows, params Control[] children)
    {
        var result = new Grid { RowDefinitions = new RowDefinitions(rows) };
        for (int i = 0; i < children.Length; i++)
        {
            Grid.SetRow(children[i],i);
            result.Children.Add(children[i]);
        }
        return result;
    }

    Control BuildLayout()
    {
        var finish = Action("CrossClose", Say("关闭", "Close"));
        finish.Click += (_, _) => Close();
        var title = Line(Title ?? "", 19);
        title.FontWeight = FontWeight.SemiBold;
        basketButton.IsVisible=service is ISharedBasket;
        basketButton.Click+=async (_,_)=>await UseBasketAsync();
        var header = new Border
        {
            Background = Panel, Padding = new Thickness(18, 12),
            Child = Row("Auto,*,Auto,Auto", title,
                Line(Say("外库只读   ·   关闭窗口撤销外库授权", "Other libraries are read-only. Closing revokes access."), 13, Muted),
                basketButton,finish)
        };
        add.HorizontalAlignment = HorizontalAlignment.Stretch;
        var filters = new StackPanel { Spacing = 10, Margin = new Thickness(15, 16) };
        filters.Children.Add(Line(Say("查找范围", "Search scope"), 14, Amber));
        filters.Children.Add(add);
        filters.Children.Add(Hint(Say("请选择已关闭的资料库，逐库确认可见的包。", "Select closed libraries and approve their packs individually.")));
        filters.Children.Add(scopeList);
        filters.Children.Add(current);
        filters.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 6), Background = Divider });
        filters.Children.Add(Line(Say("物件类型", "Asset type"), 13));
        filters.Children.Add(kind);
        filters.Children.Add(Line(Say("高度上限 · 毫米", "Maximum height · mm"), 13));
        filters.Children.Add(height);
        filters.Children.Add(Line(Say("宽度上限 · 毫米","Maximum width · mm"),13));
        filters.Children.Add(widthLimit);
        filters.Children.Add(Line(Say("文件格式与主色","Format and main color"),13));
        filters.Children.Add(fileFormat);
        filters.Children.Add(mainColor);
        filters.Children.Add(noParts);
        filters.Children.Add(copies);
        var sidebar = new Border { Background = Rail, BorderBrush = Divider, BorderThickness = new Thickness(0,0,1,0),
            Child = new ScrollViewer { Content = filters, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        filename.Name = "CrossReferenceName";
        filename.Margin = new Thickness(0, 0, 0, 0);
        var commands = new StackPanel { Spacing = 9, Margin = new Thickness(0, 0, 0, 14) };
        commands.Children.Add(Row("Auto,*,Auto,Auto", mode, query, find, stop));
        commands.Children.Add(Row("*,Auto,Auto", without, picture, remove));
        commands.Children.Add(filename);
        commands.Children.Add(progress);
        commands.Children.Add(status);
        commands.Children.Add(warning);
        viewport.Content = results;
        var footer = Row("*,Auto,Auto,Auto", Hint(Say("编辑物件前，请单独打开所属资料库。",
            "Open the owning library to edit an asset.")), pageNumber, previous, next);
        footer.Margin = new Thickness(0, 10, 0, 0);
        var main = Sections("Auto,*,Auto", commands, viewport, footer);
        main.Margin = new Thickness(17, 16, 17, 13);
        var body = Row("238,*", sidebar, main);
        body.ColumnSpacing = 0;
        return Sections("Auto,*",header,body);
    }
}
