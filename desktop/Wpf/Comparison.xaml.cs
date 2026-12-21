using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class Comparison : UserControl
{
    sealed record Slot(string Id,string Name,string Source,string Role,string Size,string Stats,
        string Placeholder,ImageSource? Photo=null,bool Ready=false,string Action="",bool CanAdd=false);
    readonly MainWindow owner;
    readonly Workspace model;
    readonly string[] ids;
    readonly string? scope;
    readonly string? instance;
    readonly CancellationTokenSource stop=new();
    bool Current=>IsLoaded && model.Online && model.Page?.ScopeEpoch==scope &&
        model.Page?.InstanceId==instance && model.Desk?.ScopeEpoch==scope && !stop.IsCancellationRequested;
    public Comparison(MainWindow owner,string[] ids)
    {
        this.owner=owner;
        model=owner.Model;
        this.ids=ids.ToArray();
        scope=model.Page?.ScopeEpoch;
        instance=model.Page?.InstanceId;
        InitializeComponent();
        Plan.Content=Phrase($"仅用这 {ids.Length} 件建方案");
        Sample.Visibility=model.Demo && ids.SequenceEqual(Workspace.Lamps)?Visibility.Visible:Visibility.Collapsed;
        foreach(string id in ids)
            Cards.Children.Add(new ContentPresenter{ContentTemplate=(DataTemplate)FindResource("ComparisonSlot"),
                Content=new Slot(id,"","","","","",TextOf("载入预览…"))});
        SizeChanged+=(_,_)=>Cards.Columns=Math.Clamp((int)((ActualWidth-18)/235),1,ids.Length);
        Loaded+=(_,_)=>{model.PropertyChanged+=Changed;Sync();};
        Unloaded+=(_,_)=>{model.PropertyChanged-=Changed;stop.Cancel();};
        Status.Text=TextOf("正在核对物件…");
    }
    void Changed(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName is nameof(model.Page) or nameof(model.Desk) or nameof(model.Online) or
            nameof(model.Saving) or nameof(model.PendingOperation))
        {
            if(!Current){Window.GetWindow(this)?.Close();return;}
            Sync();
        }
    }
    void Sync()
    {
        var basket=model.Desk?.Basket??[];
        Heading.Text=Phrase($"并排对比  {ids.Length} 件    /    篮中 {basket.Length} 件");
        bool enabled=Current && !model.Saving && model.PendingOperation==null;
        bool ready=true;
        foreach(ContentPresenter node in Cards.Children)
        {
            var slot=(Slot)node.Content;
            bool collected=basket.Contains(slot.Id);
            var next=slot with {Action=collected?TextOf("已在选材篮"):TextOf("加入选材篮"),
                CanAdd=enabled && slot.Ready && !collected};
            if(next!=slot)node.Content=next;
            ready&=slot.Ready;
        }
        Plan.IsEnabled=enabled && ready;
        Sample.IsEnabled=ready;
    }
    public async Task LoadAsync()
    {
        await Task.WhenAll(ids.Select(async (id,index)=>{
            var tile=await model.ResolveAsync(id);
            if(!Current)return;
            var target=(ContentPresenter)Cards.Children[index];
            var missing=new Slot(id,TextOf("来源不可用"),"","","","",TextOf("来源不可用"));
            if(tile==null){target.Content=missing;Sync();return;}
            var image=owner.Cache.GetAsync(tile.Asset,480,stop.Token);
            var package=await model.InspectPackageAsync(tile.Asset);
            var bitmap=await image;
            if(!Current)return;
            var info=package==null?TextOf("暂无包内几何记录"):package.Representation!=null?
                string.Join("\n",Workspace.GeometryText(package).Split('\n').Skip(2).Take(3)):string.Join("\n",Workspace.GeometryText(package).Split('\n').Skip(2))+
                "\n"+(package.Engine.Length==0?TextOf("来源版本未知"):"UE "+package.Engine);
            target.Content=new Slot(id,tile.Asset.Name,tile.Origin,tile.Type+"   ·   "+(package?.Representation!=null?Workspace.FormatStatus(package.Status):tile.Role),
                Workspace.DimensionsOf(tile.Asset,package),info,bitmap==null?TextOf("暂无预览"):"",bitmap,
                !model.Local || tile.Selectable);
            Sync();
        }));
        if(!Current)return;
        Status.Text=Cards.Children.OfType<ContentPresenter>().Any(c=>c.Content is Slot {Ready:false})?
            TextOf("部分选材不可用，请核对原来源。"):
            model.Demo?TextOf("合成外观仅供辨认。缺失尺寸须另行核对。"):TextOf("尺寸未知时请先核实原件。");
        Sync();
    }
    async void Add(object sender,RoutedEventArgs args)
    {
        if(!Current || sender is not Button {DataContext:Slot {CanAdd:true} slot} ||
           model.Desk==null || model.Desk.Basket.Contains(slot.Id))return;
        try{await model.AddAsync([slot.Id]);}
        catch(CoreError error){Status.Text=error.Message;}
        catch(Exception){Status.Text=TextOf("暂时无法确认结果，请核对连接和方案版本。");}
    }
    async void Build(object sender,RoutedEventArgs args)
    {
        if(Current && Plan.IsEnabled)await owner.OpenComparedAsync(ids);
    }
    async void ShowDemo(object sender,RoutedEventArgs args)=>await owner.OpenExampleAsync();
    void Finish(object sender,RoutedEventArgs args)=>Window.GetWindow(this)?.Close();
}

public partial class MainWindow
{
    internal Task OpenComparedAsync(string[] ids)=>RunAsync(()=>EditorAsync(Model.FromIds(ids)));
    internal Task OpenExampleAsync()=>RunAsync(()=>EditorAsync(Model.Example()));
    public async Task CompareAsync(string[] ids)
    {
        if(ids.Length is <2 or >4 || ids.Distinct().Count()!=ids.Length)
        {
            Model.Notify(TextOf("请选中两到四件不同物件再对比。"));
            return;
        }
        if(!IsLoaded || !Model.Online || Model.Desk==null || Model.Page==null)return;
        var content=new Comparison(this,ids);
        var pane=Sheet(TextOf("拾景 · 对比"),Math.Max(670,ids.Length*274+62),665,content);
        if(pane.IsLoaded && content.IsLoaded)await content.LoadAsync();
    }
}
