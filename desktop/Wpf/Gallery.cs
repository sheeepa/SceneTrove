using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    public PreviewCache Cache { get; }
    public bool Scrolling=>clock?.Active==true;
    public static readonly DependencyProperty ColumnCountProperty =
        DependencyProperty.Register(nameof(ColumnCount), typeof(int), typeof(MainWindow), new PropertyMetadata(4));
    public int ColumnCount { get => (int)GetValue(ColumnCountProperty); set => SetValue(ColumnCountProperty, value); }
    public static readonly DependencyProperty RowHeightProperty =
        DependencyProperty.Register(nameof(RowHeight), typeof(double), typeof(MainWindow), new PropertyMetadata(210d));
    public double RowHeight { get => (double)GetValue(RowHeightProperty); set => SetValue(RowHeightProperty, value); }
    public ScrollViewer? Scroll => Gallery.Template.FindName("PART_ScrollViewer",Gallery) as ScrollViewer ?? Child<ScrollViewer>(Gallery);
    static T? Child<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i=0; i<VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var item = VisualTreeHelper.GetChild(root,i);
            if (item is T value) return value;
            if (Child<T>(item) is {} inner) return inner;
        }
        return null;
    }
    double preferred=205;
    public void SetScale(double pixels)
    {
        if(pixels>0 && double.IsFinite(pixels))preferred=pixels;
        if (Gallery == null || Gallery.ActualWidth < 1 || !Gallery.IsVisible) return;
        var panel=Child<FixedRowsPanel>(Gallery);
        var offset=panel?.VerticalOffset??0;
        int index = (int)(offset / RowHeight) * ColumnCount;
        double inside=offset % RowHeight;
        int chosen=Model.IndexOf(Model.Anchor);
        double chosenTop=chosen/ColumnCount*RowHeight-offset;
        bool keep=chosen>=index && chosenTop<Gallery.ActualHeight && chosenTop+RowHeight>0;
        var width = Math.Max(100, Gallery.ActualWidth - 19);
        int count=Math.Clamp((int)Math.Floor(width / preferred + .45), 1, 12);
        // Image at 1.18:1, two 27/21 DIP captions and 13 DIP inter-row space.
        var height=Math.Max(140,Math.Round((width/count-14)/1.18+61));
        if(ActualHeight<500)height=Math.Max(140,Math.Min(height,Math.Floor(Gallery.ActualHeight)-4));
        if(count==ColumnCount && height==RowHeight)return;
        ColumnCount=count;
        RowHeight=height;
        Model.Reflow(count);
        double target=index/count*height+Math.Min(inside,height-1);
        if(keep)
        {
            double start=chosen/count*height;
            target=Math.Clamp(target,start-Math.Max(0,Gallery.ActualHeight-height-4),start);
        }
        panel?.ReflowAt(target);
    }
    (string? List,int Page) prefetched;
    async void Prefetch(int first)
    {
        if (Model.Page is not {} page || page.Total <= 60) return;
        var focus = first * ColumnCount / 60;
        if (prefetched == (page.ListId,focus)) return;
        prefetched=(page.ListId,focus);
        var reading = new List<Task>();
        foreach (var offset in new[] { focus*60, (focus+1)*60, (focus-1)*60, (focus+2)*60, (focus-2)*60 })
        {
            if (offset >= 0 && offset < page.Total)
                reading.Add(RunAsync(() => Model.LoadRowAsync(offset / ColumnCount)));
        }
        await Task.WhenAll(reading);
    }
    ScrollClock? clock;
    DispatcherTimer? motion;
    long moved;
    bool scrollPending;
    // Coalesce visible-row labels while panning, then restore high-quality sampling on idle.
    void UpdateMotion()
    {
        moved=Environment.TickCount64;
        scrollPending=true;
        clock??=new ScrollClock(Dispatcher,()=>{
            if(Gallery.IsVisible && IsLoaded && WindowState!=WindowState.Minimized)Gallery.InvalidateVisual();
        });
        clock.Moved();
        if(motion is {IsEnabled:true})return;
        RenderOptions.SetBitmapScalingMode(Gallery,BitmapScalingMode.LowQuality);
        motion??=new DispatcherTimer(TimeSpan.FromMilliseconds(8),DispatcherPriority.Render,(_,_)=>{
            if(scrollPending && Scroll is {} v)
            {
                Model.VisibleRows((int)(v.VerticalOffset/RowHeight),(int)((v.VerticalOffset+v.ViewportHeight-1)/RowHeight));
                scrollPending=false;
            }
            if(Environment.TickCount64-moved>=120)
            {
                motion!.Stop();
                RenderOptions.SetBitmapScalingMode(Gallery,BitmapScalingMode.HighQuality);
            }
        },Dispatcher);
        motion.Start();
    }
    void Scrolled(object sender,ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer scroll || scroll != Scroll) return;
        var first=(int)(scroll.VerticalOffset/RowHeight);
        var end=(int)((scroll.VerticalOffset+scroll.ViewportHeight-1)/RowHeight);
        if(e.VerticalChange!=0)UpdateMotion();else Model.VisibleRows(first,end);
        Prefetch(first);
        Previous.IsEnabled=FirstOffset>0;
        Next.IsEnabled=FirstOffset+60<Model.Page?.Total;
    }
    void ZoomChanged(object sender,RoutedPropertyChangedEventArgs<double> e) => SetScale(e.NewValue);
    void Resized(object sender,SizeChangedEventArgs e) => SetScale(preferred);

    async void RowLoaded(object sender,RoutedEventArgs e)
    {
        if (sender is Strip { DataContext: GalleryRow row }) await RunAsync(() => Model.LoadRowAsync(row.Index));
    }
    async void RowChanged(object sender,DependencyPropertyChangedEventArgs e)
    {
        if (sender is Strip { IsLoaded:true } && e.NewValue is GalleryRow row)
            await RunAsync(() => Model.LoadRowAsync(row.Index));
    }

    static void ClearImage(Image image)
    {
        image.Source = null;
        if (image.Tag is CancellationTokenSource cts) { cts.Cancel(); cts.Dispose(); }
        image.Tag = null;
    }
    void PreviewUnloaded(object sender,RoutedEventArgs e) => ClearImage((Image)sender);
    void PreviewLoaded(object sender,RoutedEventArgs e) => Bind((Image)sender);
    void PreviewChanged(object sender,DependencyPropertyChangedEventArgs e) => Bind((Image)sender);

    async void Bind(Image image)
    {
        ClearImage(image);
        if (!image.IsLoaded || image.DataContext is not Tile tile) return;
        var cts = new CancellationTokenSource();
        image.Tag = cts;
        var view = Model.Page?.ListId;
        int size = (RowHeight-61)*1.18*VisualTreeHelper.GetDpi(this).DpiScaleX > 240 ? 360 : 240;
        tile.Preview=PreviewState.Loading;
        var bitmap = await Cache.GetAsync(tile.Asset,size,cts.Token, state => {
            if(image.Tag==cts && image.DataContext==tile && view==Model.Page?.ListId)tile.Preview=state;
        });
        if (view == Model.Page?.ListId && image.Tag == cts && image.DataContext == tile)
        {
            image.Source = bitmap;
            if(bitmap!=null)tile.Preview=PreviewState.Ready;
        }
    }

    async void UpdatePreview()
    {
        var detail = Model.Detail;
        Large.Source = null;
        if (detail == null) return;
        DetailImageState.Text=TextOf("载入预览…");
        var image=await Cache.GetAsync(detail.Item,512,default);
        if (!ReferenceEquals(Model.Detail,detail))return;
        Large.Source=image;
        DetailImageState.Text=image!=null?"":detail.Evidence.Contains("embedded")?
            TextOf("预览读取失败"):Workspace.PreviewInfo(detail);
    }

    public void Restore()=>RevealCard(true);
    void RevealCard(bool focus=false)
    {
        int index = Model.IndexOf(Model.Anchor);
        if (index < 0 || index / ColumnCount >= Model.Rows.Length) return;
        var row = Model.Rows[index / ColumnCount];
        Gallery.ScrollIntoView(row);
        Gallery.UpdateLayout();
        if(!focus || Gallery.ItemContainerGenerator.ContainerFromItem(row) is not ListBoxItem item ||
           Child<Strip>(item) is not {} group || index%ColumnCount>=group.Children.Count)return;
        var card=Child<Button>(group.Children[index%ColumnCount]);
        if(card?.DataContext is Tile tile && tile.Asset.AssetId==Model.Anchor)
        {
            FocusManager.SetFocusedElement(this,card);
            if(ShowActivated)card.Focus();
        }
    }
}
