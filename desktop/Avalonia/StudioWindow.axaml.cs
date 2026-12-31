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
        model.ScopeChanged += ClearScope;
        model.LocationChanged += ResetPosition;
        model.Gallery.Changed += RefreshBar;
        Directories.AddHandler(TreeViewItem.ExpandedEvent, (_, e) =>
        {
            if (e.Source is TreeViewItem { DataContext: Branch folder }) Run(() => Model.Desk.ExpandAsync(folder));
        });
        AddHandler(KeyDownEvent, Shortcut, RoutingStrategies.Tunnel);
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1150) };
        timer.Tick += async (_, _) => await Model.TickAsync();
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
        var l = Model.L;
        var entries = new List<Control>();
        void Item(string name, string key)
        {
            var item = new MenuItem { Header = name, Tag = key };
            item.Click += ActionClick;
            entries.Add(item);
        }
        if (!Navigation.IsVisible)
        {
            Item(l.Gallery,"all"); Item(l.Packs,"packs"); Item(l.Favorite,"favorites"); Item(l.Plans,"scenes");
            entries.Add(new Separator());
        }
        Item(l.Collect,"collect"); Item(l.CollectFolder,"collectFolder"); Item(l.Link,"link");
        Item(l.TransferHistory,"fileHistory");
        if(!Model.Gallery.AtPacks)Item(Say("粘贴参考图   Ctrl+Shift+V","Paste reference image   Ctrl+Shift+V"),"pasteReference");
        if(Model.Projects!=null)Item(Say("模拟交付记录","Simulation history"),"projectHistory");
        Item(l.Files,"files");
        Item(l.Conditions,"conditions");
        if(!Navigation.IsVisible) Item(l.Collections,"collections");
        if (Model.AnySelection)
        {
            if(Model.Projects!=null)Item(Say("工程交付与使用记录","Project delivery and history"),"project");
            Item(l.Export,"exportFiles"); Item(l.Locate,"locate"); Item(l.CopyFiles,"copyFiles");
            var copy=new MenuItem {Header=Say("打开与复制单件信息","Open or copy item details")};
            foreach(var (key,title) in new[]{
                ("openAsset",Say("用默认应用打开…","Open in default application…")),("openWith",Say("选择打开方式…","Open with…")),
                ("copyName",Say("原名","Original name")),("copyPath",Say("本机路径","Local path")),
                ("copyPreview",Say("预览图","Preview")),("copyTechnical",Say("技术信息 · JSON","Technical data · JSON"))})
            {
                var verb=new MenuItem {Tag=key,Header=title};
                verb.Click+=ActionClick;
                copy.Items.Add(verb);
            }
            entries.Add(copy);
            Item(l.Organize,"organize");
            if(Model.Sheets!=null)Item(Say("分类与标签词表","Categories and tags"),"vocabulary");
            if(Model.Sheets!=null)Item(Say("整理资料交换 · CSV / JSON","Metadata exchange · CSV / JSON"),"sheets");
            if(Model.Products!=null)Item(Say("主包与公共资料","Product packs"),"products");
            Item(l.Evidence,"evidence");
            Item(l.Rights,"rights");
            Item(l.Analyze,"analyze");
        }
        Item(Say("撤回上次整理","Undo organization edit"),"undoMetadata");
        Item(l.Group,"manage");
        Item(l.Task,"tasks");
        Item(Say("收起到托盘","Hide in tray"),"tray");
        Item(l.Backup,"backup");
        Item(Say("跨库查找与归档","Libraries and archives"),"exchange");
        entries.Add(new Separator());
        Item(l.Models,"models"); Item(l.Access,"access"); Item(l.Inspect,"presets");
        if(Model.Sheets!=null)
        {
            Item(Say("自定义检查","Custom checks"),"rules");
            Item(Say("批量检查与导出","Batch checks and export"),"batchChecks");
        }
        entries.Add(new Separator());
        if(Model.Sheets!=null)Item(Say("版本与恢复","Version and recovery"),"version");
        Item(l.Language,"language"); Item(l.Help,"help");
        More.ContextMenu = new ContextMenu { ItemsSource = entries };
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
        switch (key)
        {
            case "all" or "packs" or "favorites" or "basket" or "files": await Model.NavigateAsync(key); break;
            case "link": await library.LinkAsync(); break;
            case "collect" or "collectFolder": await Transfers.ChooseAsync(key=="collectFolder"); break;
            case "locate" or "copyFiles": await Transfers.OfferAsync(key=="locate"); break;
            case "exportFiles": await Transfers.ExportAsync(); break;
            case "openAsset" or "openWith": await FileActions.OpenAsync(key=="openWith");break;
            case "pasteReference": await FileActions.PasteAsync();break;
            case "copyName" or "copyPath" or "copyPreview" or "copyTechnical":await FileActions.CopyAsync(key);break;
            case "fileHistory": await Transfers.HistoryAsync(); break;
            case "tasks": await library.TasksAsync(); break;
            case "tray": ToTray(); break;
            case "backup": await library.BackupAsync(); break;
            case "exchange": await ExchangeDialogs.RunAsync(this,Model); break;
            case "pauseIndex" when Model.Jobs!=null: await Model.Jobs.PauseAsync(default); break;
            case "cancelIndex" when Model.Jobs!=null: await Model.Jobs.CancelAsync(default); break;
            case "manage": await library.PacksAsync(); break;
            case "refresh": await library.RefreshAsync(); break;
            case "pause": Model.Desk.PauseScan(); break;
            case "search": await Model.SearchAsync(); break;
            case "restore-quick": await Model.Desk.RestoreQuickAsync(); Model.Refresh(); break;
            case "suggestions": await Model.Desk.ToggleSuggestionsAsync(); Model.Refresh(); break;
            case "cancel": Model.CancelSearch(); break;
            case "back" or "forward": await Model.Gallery.HistoryAsync(key == "back"); break;
            case "reset": Model.Gallery.Defaults(); await Model.SearchAsync(); break;
            case "attributes": await ChooseAttributesAsync(); break;
            case "filter": Model.EditingFilters = !Model.EditingFilters; break;
            case "multi": Model.Gallery.Multi = !Model.Gallery.Multi; break;
            case "deselect": Model.Desk.ClearSelection(); Model.CloseInspector(); break;
            case "favorite": await Model.Selection.StarAsync(); break;
            case "add": await Model.Selection.BasketAsync(); break;
            case "inspect": await InspectAsync(); break;
            case "close": Model.CloseInspector(); Wall.Focus(); break;
            case "compare": await selection.CompareAsync(); Wall.Focus(); break;
            case "save": await selection.EditAsync(null); break;
            case "scenes": await selection.PlansAsync(); break;
            case "notes": await selection.NotesAsync(); break;
            case "undo": await Model.Desk.UndoAsync(); break;
            case "access": await access.ShowAsync(); break;
            case "models": await models.OpenAsync(); break;
            case "collections": await collections.OpenAsync(); break;
            case "conditions": await collections.BuildAsync(); break;
            case "evidence": await EvidenceDialogs.ReviewAsync(this,Model); break;
            case "vocabulary": await TermDialogs.OpenAsync(this,Model); break;
            case "sheets": await SheetDialogs.OpenAsync(this,Model); break;
            case "products": await ProductDialogs.OpenAsync(this,Model); break;
            case "organize": await organization.EditAsync(); break;
            case "analyze": await organization.AnalyzeAsync(); break;
            case "undoMetadata": await organization.UndoAsync(); break;
            case "cancelTask": Model.Tasks.Cancel(); break;
            case "rights" when Model.Rights is {} rights:
                await RightsDialogs.EditAsync(this,rights,await Model.SelectedReferencesAsync()); break;
            case "relations" when Model.Relations!=null && Model.Rights!=null && Model.Desk.Detail?.Item is {} focus:
                await new RelationWindow(Model.Relations, Model.Rights,new(Model.LibraryId,focus.AssetId,focus.Rev)).ShowDialog(this); break;
            case "viewer" when Model.Viewer!=null && Model.Desk.Detail?.Item is {} item:
                var viewer=new ViewerWindow(Model.Viewer,new(Model.LibraryId,item.AssetId,item.Rev),item.Name,
                    ct=>Model.Desk.ThumbnailAsync(item,ct));
                await viewer.ShowDialog(this);
                if(viewer.CoverChanged)
                {
                    Pictures.Clear();
                    await Model.Desk.PollAsync();
                    await Model.Desk.RefreshAsync(false);
                    await Model.Gallery.ReadPacksAsync();
                    if(Model.Inspecting) await Model.Desk.ShowAsync(item.AssetId);
                }
                break;
            case "channels" when Model.Textures!=null && Model.Desk.Detail?.Item is {} picture:
                await new TextureWindow(Model.Textures,new(Model.LibraryId,picture.AssetId,picture.Rev),picture.Name).ShowDialog(this); break;
            case "rules": await QualityDialogs.ManageAsync(this,Model); break;
            case "batchChecks": await QualityDialogs.BatchAsync(this,Model); break;
            case "presets": await library.PresetsAsync(); break;
            case "validate": await library.ValidateAsync(); break;
            case "similar" or "picture": await library.PictureAsync(key == "similar"); break;
            case "language":
                Language.Set(!Model.English);
                Model.Relabel();
                DataContext = null;
                DataContext = Model;
                ArrangeGallery();
                if (!saveLanguage(Model.English))
                    Model.Inform(Say("语言设置仅本次有效。", "Language changed for this session only."));
                break;
            case "projectHistory": await ProjectDialogs.HistoryAsync(this,Model); break;
            case "project": await ProjectDialogs.OpenAsync(this,Model); break;
            case "version": await VersionAsync(); break;
            case "help":
                await Dialogs.AskAsync(this, Model.L.Help, Say(
                    "链接总目录后，拾景会发现资产包并建立预览。单击选择，双击显示详情，按住 Ctrl 加选，Shift 连选。\n\nCtrl+F  查找      Ctrl+B  选材篮      Ctrl+Z  撤回\nEnter  详情      Esc  返回      F5  刷新",
                    "Link a parent folder to discover packs. Click to select, double-click for details. Ctrl adds to selection and Shift selects a range.\n\nCtrl+F  Search     Ctrl+B  Basket     Ctrl+Z  Undo\nEnter  Details     Esc  Back     F5  Refresh"));
                break;
            case "dismiss": Model.Inform(""); break;
        }
        RefreshBar();
    }
}
