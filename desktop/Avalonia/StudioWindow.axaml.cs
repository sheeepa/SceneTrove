using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SceneTrove.Contracts;
using SceneTrove.Presentation;
using SceneTrove.Presentation.Gallery;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class StudioWindow : Window
{
    readonly DispatcherTimer timer;
    readonly Func<bool, bool> saveLanguage;
    readonly LibraryDialogs library;
    internal FileDialogs Transfers { get; }
    internal DesktopExchange FileActions {get;}
    readonly SelectionDialogs selection;
    readonly AccessDialogs access;
    readonly ModelDialogs models;
    readonly CollectionDialogs collections;
    readonly OrganizationDialogs organization;
    public StudioShell Model { get; }
    internal Pictures Pictures { get; }
    public Func<ValueTask>? StopSession { get; set; }
    bool closing, stopped;
    public StudioWindow(StudioShell model, Func<bool, bool> saveLanguage, bool automatic = true)
    {
        Model = model;
        this.saveLanguage = saveLanguage;
        Pictures = new(model.Desk);
        InitializeComponent();
        DataContext = model;
        library = new(this, model);
        Transfers = new(this,model);
        Transfers.Attach(DragOriginal);
        FileActions=new(this,model,library);
        FileActions.BindReference(QueryBox);
        selection = new(this, model, Pictures);
        access = new(this, model);
        models = new(this,model);
        collections = new(this,model);
        organization = new(this,model);
        RegisterCommands();
        model.ScopeChanged += ClearScope;
        model.LocationChanged += ResetPosition;
        model.Gallery.Changed += RefreshBar;
        Directories.AddHandler(TreeViewItem.ExpandedEvent, (_, e) =>
        {
            if (e.Source is TreeViewItem { DataContext: Branch folder }) Run(() => Model.Desk.ExpandAsync(folder));
        });
        AddHandler(KeyDownEvent, Shortcut, RoutingStrategies.Tunnel);
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1150) };
        timer.Tick += async (_, _) =>
        {
            await Model.TickAsync();
            await PollEditorsAsync();
        };
        Opened += (_, _) =>
        {
            RefreshBar();
            ArrangeGallery();
            if (automatic) timer.Start();
        };
        SizeChanged += (_, _) => Dispatcher.UIThread.Post(ArrangeGallery, DispatcherPriority.Loaded);
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            timer.Stop();
            Model.Desk.Editors?.StopWatching();
            ClearTray();
            model.ScopeChanged -= ClearScope;
            model.LocationChanged -= ResetPosition;
            model.Gallery.Changed -= RefreshBar;
            Pictures.Clear();
        };
    }

    internal async void Run(Func<Task> action) => await Model.RunAsync(action);
    internal void LoadRow(GalleryRow row)
    {
        if (row.Cards.Length < Model.Desk.Columns) Run(() => Model.Desk.LoadRowAsync(row.Index));
    }

    void ClearScope()
    {
        Pictures.Clear();
        Model.CloseInspector();
    }

    void ResetPosition()
    {
        if (Model.Gallery.AtPacks && CoverWall.ItemCount > 0) CoverWall.ScrollIntoView(0);
        else if (Wall.ItemCount > 0) Wall.ScrollIntoView(0);
        RefreshBar();
    }

    void RefreshBar()
    {
        UpdateEditorBar();
        string location = Model.Gallery.Location;
        foreach (var button in new[] { Packs, All, Favorites, BasketAction, Scenes, Collections })
            button.Classes.Set("active", (string?)button.Tag == (location == "pack" ? "packs" : location));
        ResetAction.IsVisible = Model.Gallery.Filtered;
    }

    void ViewportChanged(object? sender, SizeChangedEventArgs e) => ArrangeGallery();
    void ArrangeGallery()
    {
        if (Navigation == null || Viewport == null) return;
        bool compact = Bounds.Width < 1050 || Bounds.Width < 1250 && Model.Inspecting;
        History.IsVisible = Bounds.Width >= 980;
        Wordmark.Width = Bounds.Width < 980 ? (Model.English ? 161 : 109) : 190;
        Submark.IsVisible = Bounds.Width >= 980 && !Model.English;
        Navigation.IsVisible = !compact || !Model.Inspecting && Bounds.Width >= 940;
        Inspector.Width = Bounds.Width < 1000 ? 260 : 307;
        Zoom.IsVisible = Viewport.Bounds.Width >= 575;
        MultiAction.IsVisible = Viewport.Bounds.Width >= 460 && !Model.Gallery.AtPacks;
        Model.Gallery.Arrange(Math.Max(225, Viewport.Bounds.Width - 30));
    }

    internal void TilePressed(Tile tile, KeyModifiers mods)
    {
        Wall.Focus();
        Run(() => Model.SelectAsync(tile, mods.HasFlag(KeyModifiers.Control), mods.HasFlag(KeyModifiers.Shift), false));
    }

    internal void TileOpened(Tile tile) => Run(async () =>
    {
        Model.Inspecting = true;
        await Model.Desk.ShowAsync(tile.Asset.AssetId);
    });

    internal void PackPressed(CoverTile tile) => Run(() => Model.NavigateAsync("pack", tile.Pack));

    void FolderSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (Directories.SelectedItem is Branch { Count: > 0 } folder)
            Run(() => Model.NavigateAsync("folder", folder: folder));
    }

    void QueryKey(object? sender, KeyEventArgs args)
    {
        if (args.Key != Key.Enter || args.Handled) return;
        args.Handled = true;
        Run(Model.SearchAsync);
    }

    void Shortcut(object? sender, KeyEventArgs e)
    {
        var d = Model.Desk;
        if(e.KeyModifiers==(KeyModifiers.Control|KeyModifiers.Shift) && e.Key==Key.V &&
           !Model.Gallery.AtPacks && !Model.Tasks.Busy && (QueryBox.IsKeyboardFocusWithin || e.Source is not TextBox))
        {
            e.Handled=true;
            Run(FileActions.PasteAsync);
            return;
        }
        if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.F)
        {
            QueryBox.Focus();
            QueryBox.SelectAll();
            e.Handled = true;
            return;
        }
        if (e.Source is Control c && (c is TextBox or ComboBox || c.FindAncestorOfType<TextBox>() != null)) return;
        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.Escape:
                if (Model.Loading) Model.CancelSearch();
                else if (Model.Inspecting) Model.CloseInspector();
                else if (Model.EditingFilters) Model.EditingFilters = false;
                else d.ClearSelection();
                break;
            case Key.C when ctrl && Model.AnySelection: Run(()=>Transfers.OfferAsync(false));break;
            case Key.O when ctrl: Run(()=>Transfers.ChooseAsync(false));break;
            case Key.E when ctrl && Model.AnySelection: Run(Transfers.ExportAsync);break;
            case Key.A when ctrl: d.SelectLoaded(); break;
            case Key.Z when ctrl && d.CanUndo: Run(async () => await d.UndoAsync()); break;
            case Key.F5: Run(library.RefreshAsync); break;
            case Key.Enter when !Model.Gallery.AtPacks && d.Anchor != null: Run(InspectAsync); break;
            case Key.B when e.KeyModifiers==KeyModifiers.Alt && Model.AnySelection:
                Run(()=>ExecuteAsync("ueLocate"));break;
            case Key.B when ctrl && Model.AnySelection: Run(Model.Selection.BasketAsync); break;
            case Key.Left or Key.Right or Key.Up or Key.Down when !Model.Gallery.AtPacks && Wall.IsKeyboardFocusWithin:
                var delta = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -d.Columns, _ => d.Columns };
                Run(async () =>
                {
                    await d.StepAsync(delta);
                    int index = d.IndexOf(d.Anchor);
                    if (index >= 0) Wall.ScrollIntoView(index / d.Columns);
                });
                break;
            default: return;
        }
        e.Handled = true;
    }

    void MenuClick(object? sender, RoutedEventArgs e)
    {
        More.ContextMenu = new ContextMenu { ItemsSource = MenuEntries() };
        More.ContextMenu.Open(More);
    }

    void ActionClick(object? sender, RoutedEventArgs args)
    {
        if (sender is Control { Tag: string key }) Run(() => ExecuteAsync(key));
    }

    async Task InspectAsync()
    {
        var d = Model.Desk;
        if ((d.Anchor ?? d.Selected.FirstOrDefault()) is not {} id) return;
        Model.Inspecting = true;
        await d.ShowAsync(id);
    }

    internal async Task ExecuteAsync(string key)
    {
        if(commands.TryGetValue(key,out var command))await command.Run();
        RefreshBar();
    }
}
