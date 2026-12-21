using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow : Window
{
    public Workspace Model { get; }
    public MainWindow(Workspace model)
    {
        Model = model;
        Cache = new PreviewCache(Model);
        InitializeComponent();
        DataContext = model;
        LanguageButton.Content=NavLanguage.Content=MenuLanguage.Content=LanguageSession.Target;
        ConfigureStudio();
        ConfigureRecovery();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        SizeChanged+=(_,_)=>Fit();
        Loaded+=(_,_)=>Fit();
        Closing+=(_,e)=>{
            if (Panel is {IsVisible:true} panel)
            {
                panel.Close();
                if(panel.IsVisible)e.Cancel=true;
            }
        };
        Closed+=(_,_)=>{clock?.Dispose();motion?.Stop();HidePacks();};
        RenderOptions.SetBitmapScalingMode(Gallery,BitmapScalingMode.HighQuality);
        PackScroll.SizeChanged+=(_,_)=>ArrangeCovers();
        UpdateTools();
        TextCompositionManager.AddPreviewTextInputStartHandler(Query, (_, _) => CompositionChanged(true));
        TextCompositionManager.AddPreviewTextInputHandler(Query, (_, _) => CompositionChanged(false));
        Query.LostKeyboardFocus += (_, _) => CompositionChanged(false);
        Model.PropertyChanged += (_, e) =>
        {
            if(e.PropertyName is nameof(Model.IntelligenceNote) or nameof(Model.Online) or nameof(Model.ScanSource)
                or nameof(Model.Scanning) or nameof(Model.Sources) or nameof(Model.ScanStage) or nameof(Model.ScanSummary)
                or nameof(Model.PauseRequested) or nameof(Model.CanHoldIndex) or nameof(Model.ObservedIndex))RefreshActivity();
            if (e.PropertyName is nameof(Model.UseSemantic) or nameof(Model.HasPicture) or nameof(Model.NeedsPicture))
            {
                ShowSearchMode();
                SyncIntent();
            }
            if (e.PropertyName == nameof(Model.Desk) && Model.Desk == null &&
                Panel?.Content is not Border {Child:SceneEditor} && !(Model.Local && Panel?.Content is Border {Child:TaskCenter}))
                Panel?.Close();
            if (e.PropertyName is nameof(Model.Detail) or nameof(Model.Desk) or nameof(Model.Page) or
                nameof(Model.Online) or nameof(Model.Selected) or nameof(Model.Saving) or nameof(Model.Sources) or nameof(Model.Scanning) or nameof(Model.Folders) or nameof(Model.Package)) UpdateTools();
            if(e.PropertyName==nameof(Model.QueryProblem))
            {
                RetryQuery.Visibility=Visibility.Collapsed;
                ShowQueryError();
            }
            if(e.PropertyName==nameof(Model.Detail))
            {
                Fit();
                if(Model.Detail!=null)CloseSidebar();
                InspectorScroll.ScrollToTop();
                UpdatePreview();
                DisplayCaption();
            }
            if(e.PropertyName is nameof(Model.Online) or nameof(Model.Inspecting))
            {
                Fit();
                ShowInspectorState();
            }
            if (e.PropertyName == nameof(Model.Online) && !Model.Online) Cache.Clear();
            if (e.PropertyName != nameof(Model.Page)) return;
            SyncIntent();
            if(Model.Page==null)HidePacks(false);
            if (Model.Page == null) Scroll?.ScrollToTop();
            Previous.IsEnabled = Model.Page?.Offset > 0;
            Next.IsEnabled = Model.Page?.NextCursor != null;
        };
    }
    async Task RunAsync(Func<Task> action)
    {
        try { await action(); }
        catch (CoreError e) { Model.Notify(e.Message); }
        catch (OperationCanceledException) { Model.Notify(TextOf("操作已取消或超时")); }
        catch (Exception) { Model.Invalidate(); }
    }
    bool composing;
    void QueryKey(object sender, KeyEventArgs e)
    {
        if (!composing && e.Key == Key.Enter) { e.Handled = true; Submit(sender, e); }
    }
    async void Submit(object sender, RoutedEventArgs e) =>
        await RunAsync(() => Navigate((PackRegion.IsVisible ? new Search("",[]) : Model.Filter) with { Name = Query.Text.Trim(),
            Description=Model.CanSearch ? Model.UseSemantic && !string.IsNullOrWhiteSpace(Query.Text) : Model.Demo && (Query.Text.Contains('，') || Query.Text.Contains(',') || Model.Filter.Description && !string.IsNullOrWhiteSpace(Query.Text)) },true));
    async void Back(object sender, RoutedEventArgs e)
    {
        if(PackRegion.IsVisible){HidePacks();Query.Text=Model.KeptModifier??Model.Filter.Name;Restore();return;}
        if(!Model.CanGoBack)return;
        long prior=draftRevision;
        await RunAsync(Model.BackAsync);
        if(Model.AtPackList){await StartPacksAsync();return;}
        if(prior==draftRevision)Query.Text=Model.KeptModifier??Model.Filter.Name;
        SyncIntent();
        Restore();
    }

    async void Refresh(object sender, RoutedEventArgs e)
    {
        await RunAsync(async ()=>{await Model.RefreshAsync(false);await Model.LoadSourcesAsync();await Model.LoadTreeAsync();});
        Restore();
    }
    int FirstOffset => (int)((Scroll?.VerticalOffset ?? 0) / RowHeight) * ColumnCount / 60 * 60;
    async void PreviousPage(object sender, RoutedEventArgs e)
    {
        await RunAsync(() => Model.MoveAsync(Math.Max(0,FirstOffset - 60)));
        Restore();
    }
    async void NextPage(object sender, RoutedEventArgs e)
    {
        await RunAsync(() => Model.MoveAsync(FirstOffset + 60));
        Restore();
    }
    async void Choose(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Tile tile }) return;
        var modifiers = Keyboard.Modifiers;
        bool toggle=modifiers.HasFlag(ModifierKeys.Control) || Multiple.Active;
        bool range=modifiers.HasFlag(ModifierKeys.Shift);
        if(!CurrentTile(tile))return;
        Model.Select(tile.Asset.AssetId,toggle,range);
        if(toggle || range)Model.CloseDetail();
        else await RunAsync(() => Model.ShowAsync(tile.Asset.AssetId));
    }
    void CloseDetails(object sender, RoutedEventArgs e)
    {
        Model.CloseDetail();
        ReturnToCard();
    }
    async void Forward()
    {
        if(!Model.CanGoForward)return;
        long prior=draftRevision;
        await RunAsync(Model.ForwardAsync);
        if(Model.AtPackList){await StartPacksAsync();return;}
        if(prior==draftRevision)Query.Text=Model.KeptModifier??Model.Filter.Name;
        SyncIntent();
        Restore();
    }
    async void Step(int delta)
    {
        await RunAsync(() => Model.StepAsync(delta));
        if(Model.Detail!=null)RevealCard();
    }
    void OnKey(object sender, KeyEventArgs e)
    {
        if (composing || !IsShortcut(e)) return;
        if(e.Key==Key.Escape && MorePanel.IsVisible){DismissMore();MoreButton.Focus();e.Handled=true;return;}
        if (e.Key==Key.Escape && menuOpen){CloseSidebar();e.Handled=true;return;}
        if(e.OriginalSource is TextBox box && box!=Query && e.Key!=Key.Escape)return;
        if (e.OriginalSource is TreeViewItem || (e.OriginalSource is Button b && b.DataContext is Branch))return;
        if(PackRegion.IsVisible && !Query.IsKeyboardFocusWithin &&
            (e.Key is Key.Left or Key.Right or Key.A or Key.Escape))
        {
            if(e.Key==Key.Escape){ Back(sender,e); e.Handled=true;}
            return;
        }
        if(e.Key==Key.Escape && Model.Detail==null && (Multiple.Active || Model.Selected.Count>0))Unselect(sender,e);
        else if (e.Key == Key.Escape) CloseDetails(sender, e);
        else if ((Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F) ||
                 (e.Key == Key.OemQuestion && !Query.IsKeyboardFocusWithin))
        {
            Query.Focus();
            Query.SelectAll();
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.A && !Query.IsKeyboardFocusWithin)
        {
            Model.CloseDetail();
            Model.SelectLoaded();
            Model.Notify(TextOf("仅加选已载入的物件。"));
        }
        else if (e.SystemKey == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt) Back(sender, e);
        else if (e.SystemKey == Key.Right && Keyboard.Modifiers == ModifierKeys.Alt) Forward();
        else if (Gallery.IsKeyboardFocusWithin && e.Key is Key.Up or Key.Down)
            Step(e.Key==Key.Up?-ColumnCount:ColumnCount);
        else if (!Query.IsKeyboardFocusWithin && e.Key is Key.Left or Key.Right && !Zoom.IsKeyboardFocusWithin)
            Step(e.Key == Key.Left ? -1 : 1);
        else if (e.Key == Key.F1) Help(sender,e);
        else return;
        e.Handled = true;
    }
}
