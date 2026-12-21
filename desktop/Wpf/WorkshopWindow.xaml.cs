using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    public WorkshopWindow? Workshop {get;private set;}
    async void WorkshopClick(object sender,RoutedEventArgs e)=>await RunAsync(WorkshopAsync);
    public async Task WorkshopAsync()
    {
        if(Workshop is {IsLoaded:true})return;
        Workshop=await WorkshopWindow.Launch(this,Model,Cache,null);
    }
}
public partial class SceneEditor
{
    async void WorkshopSceneClick(object sender,RoutedEventArgs e)=>await Execute(async()=>{
        if(!Dirty && !Stale && current.Revision!="0")await WorkshopWindow.Launch(Window.GetWindow(this),model,cache,current);
    });
}

public partial class WorkshopWindow:Window
{
    readonly Workspace model;
    readonly PreviewCache cache;
    readonly Scene? scene;
    readonly List<Asset> inputs=new();
    readonly List<WorkshopInput> changes=new();
    WorkflowSettings? settings;
    WorkflowTemplate? template;
    CopyPreview? preview;
    CopyRun? recovering;
    readonly CancellationTokenSource closing=new();
    bool active,stop,building;
    int generation;
    public WorkshopWindow(Workspace model,PreviewCache cache,Scene? scene)
    {
        this.model=model;this.cache=cache;this.scene=scene;
        InitializeComponent();
        BatchLabel.Text="Batch_"+DateTime.Now.ToString("yyyyMMdd_HHmmss",System.Globalization.CultureInfo.InvariantCulture);
        Width=Math.Min(Width,SystemParameters.WorkArea.Width-15);Height=Math.Min(Height,SystemParameters.WorkArea.Height-15);
        Append.Visibility=scene==null?Visibility.Visible:Visibility.Collapsed;
        Closed+=(_,_)=>{stop=true;closing.Cancel();model.PropertyChanged-=Watch;};
    }
    void Watch(object? _,System.ComponentModel.PropertyChangedEventArgs e)
    {
        if(!IsLoaded)return;
        if(!model.Online){Close();return;}
        if(e.PropertyName is nameof(Workspace.Page) or nameof(Workspace.PendingRefresh) or nameof(Workspace.Desk))
        {
            if(settings!=null && !model.InCurrentCatalog(settings.Stamp) || scene!=null &&
                model.Desk?.Scenes.FirstOrDefault(s=>s.SceneId==scene.SceneId)?.Revision!=scene.Revision)
            {
                stop=true;InvalidatePreview();
                Message.Text=TextOf("当前范围或方案已变化，请重新打开制作台。");
                if(!active){DetailArea.Children.Clear();Members.Children.Clear();Sidebar.IsEnabled=false;}
            }
        }
    }
    public static async Task<WorkshopWindow> Launch(Window owner,Workspace model,PreviewCache cache,Scene? scene)
    {
        var items=await model.ProductionSelection(scene);
        var pane=new WorkshopWindow(model,cache,scene){Owner=owner};
        if(!owner.ShowActivated){pane.ShowActivated=false;pane.WindowStartupLocation=WindowStartupLocation.Manual;pane.Left=pane.Top=-16000;}
        pane.Show();
        await pane.Run(async()=>{
            await pane.Reload("builtin");
            foreach(var item in items)pane.AddItem(item);
            await pane.Cards();
            if(items.Length>0)await pane.Audit();
            else await pane.ShowHistory();
        });
        model.PropertyChanged+=pane.Watch;
        return pane;
    }
    async Task Run(Func<Task> action)
    {
        if(active || !IsLoaded)return;
        active=true;stop=false;Sidebar.IsEnabled=Navigation.IsEnabled=DetailArea.IsEnabled=false;
        try{await action();}
        catch(OperationCanceledException){Message.Text=TextOf("已停止。请查看记录确认最后一步。");}
        catch(CoreError error)
        {
            InvalidatePreview();
            Message.Text=error.Code switch{
                "InvalidInput"=>TextOf("请检查名称、处理选项和项目规范。"),
                "Blocked" or "ScopeChanged" or "RevisionConflict"=>TextOf("来源、目标或记录无法核实。保留现场，重新预览或到记录中核对。"),
                "Busy"=>TextOf("已有任务或资源不足，请稍后重试。"),_=>error.Message};
        }
        catch(Exception){InvalidatePreview();Message.Text=TextOf("未取得完整结果，请在记录中核对，不要重复写入。");}
        finally
        {
            active=false;Stop.Visibility=Visibility.Collapsed;
            Sidebar.IsEnabled=Navigation.IsEnabled=DetailArea.IsEnabled=true;
            if(!IsLoaded)model.PropertyChanged-=Watch;
        }
    }
    Brush Paint(string name)=>(Brush)FindResource(name);
    TextBlock Label(string value,int size=14,string color="Ink")=>new(){
        Text=value,FontSize=size,TextWrapping=TextWrapping.Wrap,Foreground=Paint(color),Margin=new Thickness(4,5,4,5)};
    Button ButtonFor(string name,string value,Func<Task> click,bool primary=false)
    {
        var b=new Button{Content=value,Name=name,Margin=new Thickness(4,7,4,3)};
        if(primary)b.Style=(Style)FindResource("Primary");
        b.Click+=async(_,_)=>await Run(click);return b;
    }
    ComboBox Menu(string name,string[] labels,int selected,string caption)
    {
        var box=new ComboBox{Name=name,Style=(Style)FindResource("SearchChoice"),ItemsSource=labels,
            Margin=new Thickness(3),MinHeight=32,MaxDropDownHeight=280,SelectedIndex=selected};
        AutomationProperties.SetName(box,caption);
        return box;
    }
    TextBox Input(string name,string value,int limit=100)
    {
        var edit=new TextBox{Name=name,Text=value,Margin=new Thickness(4,2,4,7),MaxLength=limit,MinHeight=31};
        return edit;
    }
    StackPanel Section(Panel parent)
    {
        var panel=new StackPanel();
        parent.Children.Add(new Border{Background=Paint("Panel"),CornerRadius=new CornerRadius(7),
            Padding=new Thickness(12,9,12,10),Margin=new Thickness(0,0,0,9),Child=panel});
        return panel;
    }
    void StartPage(Button? tab,string heading,string helper)
    {
        foreach(var b in Navigation.Children.OfType<Button>())
        {
            b.Foreground=Paint(b==tab?"Accent":"Subtle");
            b.Background=b==tab?Paint("Selected"):Brushes.Transparent;
        }
        applyTexture=null;
        DetailArea.Children.Clear();
        DetailArea.Children.Add(Label(heading,21));
        DetailArea.Children.Add(Label(helper,13,"Subtle"));
        Message.Text="";DetailsScroll.ScrollToTop();
    }
    void StopClick(object sender,RoutedEventArgs e)=>stop=true;
    void Invalidate(object sender,RoutedEventArgs e)=>InvalidatePreview();
    void InvalidatePreview()
    {
        generation++;preview=null;recovering=null;
        if(!IsLoaded || building)return;
        if(DetailArea.Children.OfType<WrapPanel>().Any(t=>t.Name=="Confirmation"))
        {
            DetailArea.Children.Clear();
            Message.Text=TextOf("输入已变化，请重新核对变更。");
        }
    }
    void AddItem(Asset item)
    {
        if(inputs.Count>=32 || inputs.Any(v=>v.AssetId==item.AssetId))return;
        inputs.Add(item);changes.Add(new(item.AssetId,item.Rev,"","",false));
        InvalidatePreview();
    }
    WorkshopScope Scope()
    {
        if(settings==null || template==null || changes.Count==0 || !model.InCurrentCatalog(settings.Stamp))
            throw new CoreError("RevisionConflict",TextOf("资料或登记已变化，请重新打开。"));
        return new(settings.Stamp,template.Id,template.Revision,scene?.SceneId??"",scene?.Revision??"0",changes.ToArray());
    }
    async Task Reload(string id)
    {
        settings=await model.ReadWorkflowsAsync();
        var n=Math.Max(0,Array.FindIndex(settings.Items,t=>t.Id==id));
        building=true;
        Policies.ItemsSource=settings.Items.Select(t=>t.Id=="builtin"?TextOf("内置规范")+"  ·  UE "+t.Policy.Engine:
            t.Policy.Label+"   v"+t.Revision).ToArray();
        Policies.SelectedIndex=n;
        template=settings.Items[n];building=false;InvalidatePreview();
    }
    void SelectPolicy(object sender,SelectionChangedEventArgs args)
    {
        if(building||settings==null||Policies.SelectedIndex<0)return;
        template=settings.Items[Policies.SelectedIndex];InvalidatePreview();
        if(inputs.Count>0)_=Run(Audit);
    }
}
