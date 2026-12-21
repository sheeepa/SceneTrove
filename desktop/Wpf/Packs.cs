using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;

namespace Shijing.Wpf;

public partial class MainWindow
{
    CancellationTokenSource? loadingCovers;
    readonly List<Grid> coverFrames=[];
    string? lastPack;
    double packOffset;
    void ArrangeCovers()
    {
        var width=Math.Max(1,PackScroll.ActualWidth-15);
        PackGrid.Columns=Math.Clamp((int)(width/264),1,8);
        double height=Math.Clamp((width/PackGrid.Columns-18)/1.51,128,260);
        foreach(var frame in coverFrames)frame.Height=height;
    }
    void HidePacks()
    {
        loadingCovers?.Cancel();
        loadingCovers=null;
        PackGrid.Children.Clear();
        coverFrames.Clear();
        PackRegion.Visibility=Visibility.Collapsed;
        ItemRegion.Visibility=Visibility.Visible;
        if(IsLoaded)UpdateTools();
    }
    async void PacksClick(object sender,RoutedEventArgs e)=>await StartPacksAsync();
    public async Task StartPacksAsync()
    {
        try {await DisplayPacksAsync();}
        catch(OperationCanceledException){}
        catch(Exception){Model.Notify(TextOf("封面暂不可用，仍可按名称或目录查找。"));}
    }
    async void PinCurrentClick(object sender,RoutedEventArgs e)
    {
        if(Model.Detail?.Item is not {} item)return;
        await RunAsync(async ()=>{
            var p=(await Model.ReadPacksAsync()).Items.SingleOrDefault(p=>p.SourceId==item.SourceId);
            if(p==null){Model.Notify(TextOf("该来源还没有可选物件。"));return;}
            if(p.Pinned && MessageBox.Show(this,TextOf("用当前物件替换已固定的封面？"),TextOf("包封面"),MessageBoxButton.OKCancel,
                MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            if (Model.Detail?.Item!=item) return;
            await Model.PinCoverAsync(p,item);
            await StartPacksAsync();
        });
    }
    public async Task DisplayPacksAsync(bool keepText=false)
    {
        CloseSidebar();
        HidePacks();
        if(!Model.Local)return;
        Model.CloseDetail();
        if(!keepText)Query.Clear();
        using var cts=new CancellationTokenSource();
        loadingCovers=cts;
        try
        {
            var snapshot=await Model.ReadPacksAsync();
            if(cts.IsCancellationRequested || !IsLoaded)return;
            if(snapshot.Items.Length==0)
            {
                var checks=await Model.HealthAsync();
                if(!cts.IsCancellationRequested && IsLoaded)
                    Model.Notify(checks.Any(h=>h.Pending>0)?TextOf("存在未核对的旧版包信息。请打开「资料库健康」补齐。"):TextOf("尚无可选资产包，可在工程视图查看文件。"));
                return;
            }
            ItemRegion.Visibility=Visibility.Collapsed;
            PackRegion.Visibility=Visibility.Visible;
            UpdateTools();
            PackHeader.Text=Phrase($"资产包   /   {snapshot.Items.Length}");
            Model.Notify(TextOf("按当前可见来源展示。点击封面查看该包物件。"));
            var jobs=new List<(Pack Pack,Image Image,TextBlock Tag,TextBlock Caption)>();
            Button? prior=null;
            foreach(var item in snapshot.Items.OrderBy(p=>Model.LabelFor(p.SourceId)))
            {
                var name=Model.LabelFor(item.SourceId);
                int total=item.Meshes+item.Blueprints;
                var body=new StackPanel();
                var header=new Grid{Height=172,Background=(Brush)FindResource("Media"),ClipToBounds=true};
                coverFrames.Add(header);
                var badge=Text(TextOf("载入封面…"),12);
                badge.Margin=new Thickness(0);
                badge.HorizontalAlignment=HorizontalAlignment.Center;
                badge.Foreground=(Brush)FindResource("Subtle");
                var image=new Image{Stretch=Stretch.Uniform};
                header.Children.Add(image);header.Children.Add(badge);
                body.Children.Add(header);
                var line=new DockPanel{Margin=new Thickness(0,6,1,3)};
                var count=Text(Phrase($"{total} 件"),13);
                count.Margin=new Thickness(6,0,0,0);
                count.Foreground=(Brush)FindResource("Subtle");
                DockPanel.SetDock(count,Dock.Right);line.Children.Add(count);
                var label=Text(name,15);
                label.Foreground=(Brush)FindResource("Ink");
                label.Margin=new Thickness(1,0,0,0);
                label.TextTrimming=TextTrimming.CharacterEllipsis;
                label.TextWrapping=TextWrapping.NoWrap;label.FontWeight=FontWeights.SemiBold;
                line.Children.Add(label);
                body.Children.Add(line);
                async Task Go(bool project)
                {
                    if(!PackRegion.IsVisible || snapshot.ScopeEpoch!=Model.Page?.ScopeEpoch)return;
                    lastPack=item.SourceId;
                    packOffset=PackScroll.VerticalOffset;
                    HidePacks();
                    await RunAsync(()=>Model.OpenPackAsync(item.SourceId,project));
                }
                var b=new Button{Content=body,Padding=new Thickness(0),Margin=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    Background=Brushes.Transparent,ToolTip=Phrase($"{name}\n静态网格 {item.Meshes}    组合蓝图 {item.Blueprints}\n预览覆盖 {item.Images} / {total}")};
                if(item.SourceId==lastPack)prior=b;
                System.Windows.Automation.AutomationProperties.SetName(b,Phrase($"{name}，查看 {total} 件物件"));
                b.Click+=async (_,_)=>await Go(false);
                var card=new StackPanel{Margin=new Thickness(8,0,8,14)};
                card.Children.Add(b);
                var actions=new DockPanel();
                Button Action(string text,RoutedEventHandler handler)
                {
                    var action=ActionButton(text,handler);
                    action.Style=(Style)FindResource("Quiet");
                    action.Padding=new Thickness(4,3,4,3);
                    action.Foreground=(Brush)FindResource("Subtle");
                    action.FontSize=12;
                    DockPanel.SetDock(action,Dock.Right);
                    return action;
                }
                actions.Children.Add(Action(TextOf("工程目录"),async (_,_)=>await Go(true)));
                if(item.Pinned)actions.Children.Add(Action(TextOf("恢复自动"),async (_,_)=>await RunAsync(async ()=>{
                    await Model.PinCoverAsync(item,null);
                    await StartPacksAsync();
                })));
                var description=Text(Phrase($"{item.Images} 件有图"),12);
                description.Margin=new Thickness(2,0,0,0);
                description.Foreground=(Brush)FindResource("Subtle");
                jobs.Add((item,image,badge,description));
                actions.Children.Add(description);
                card.Children.Add(actions);PackGrid.Children.Add(card);
            }
            PackRegion.UpdateLayout();
            ArrangeCovers();
            PackScroll.ScrollToVerticalOffset(prior==null?0:packOffset);
            prior?.Focus();
            foreach(var job in jobs)
            {
                if(cts.IsCancellationRequested)return;
                try
                {
                    var cover=await Model.ReadCoverAsync(snapshot,job.Pack,cts.Token);
                    var bitmap=await Task.Run(()=>PreviewCache.Decode(cover.Pixels,576),cts.Token);
                    if(cts.IsCancellationRequested)return;
                    job.Image.Source=bitmap;
                    var label=(cover.Stale?TextOf("原固定图失效 · "):"")+(cover.Origin switch{
                        "Pinned"=>TextOf("手动固定"),"Showcase"=>TextOf("Showcase 缩略图"),"Original"=>TextOf("原包图片"),
                        "Stage"=>TextOf("关卡缩略图"),"Montage"=>TextOf("物件组图"),
                        _=>Model.Sources.Any(s=>s.SourceId==job.Pack.SourceId && s.PendingPreviews>0)?
                            TextOf("待提取"):TextOf("暂无可用图片")});
                    job.Tag.Text=label;
                    job.Tag.Visibility=Visible(bitmap==null || cover.Stale);
                    if(cover.Stale && bitmap!=null)
                    {
                        job.Tag.Background=(Brush)FindResource("Overlay");
                        job.Tag.VerticalAlignment=VerticalAlignment.Bottom;
                    }
                    job.Caption.Text=label+"   ·   "+job.Caption.Text;
                }
                catch(OperationCanceledException){throw;}
                catch(Exception) when(!cts.IsCancellationRequested)
                {
                    job.Tag.Text=TextOf("预览读取失败");
                }
            }
        }
        finally {if(loadingCovers==cts)loadingCovers=null;}
    }
}
