using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

// This observer never owns a scan or an index worker. Closing it detaches observation only.
public partial class TaskCenter : UserControl
{
    readonly Workspace model;
    readonly MainWindow owner;
    readonly DispatcherTimer monitor=new(){Interval=TimeSpan.FromSeconds(1)};
    bool reading;
    public TaskCenter(MainWindow window)
    {
        owner=window;
        model=window.Model;
        InitializeComponent();
        Loaded+=(_,_)=>{model.PropertyChanged+=ModelChanged;Render();monitor.Start();};
        Unloaded+=(_,_)=>{monitor.Stop();model.PropertyChanged-=ModelChanged;};
        monitor.Tick+=async (_,_)=>{
            if(model.ObservedIndex?.Running==true && !model.AutomaticEnabled &&
               !model.Scanning && !reading)await Fetch(false);
        };
    }
    void ModelChanged(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName is nameof(model.Tasks) or nameof(model.IntelligenceNote) or nameof(model.CanHoldIndex))
            Render();
    }
    void Render()
    {
        var list=model.Tasks;
        Empty.Visibility=list.Count==0?Visibility.Visible:Visibility.Collapsed;
        Models.Visibility=model.CanSearch && model.ObservedIndex==null?Visibility.Visible:Visibility.Collapsed;
        var current=Rows.Children.OfType<ContentPresenter>().ToDictionary(p=>((WorkCard)p.Content).Id);
        var present=list.Select(item=>item.Id).ToHashSet();
        foreach(var (id,node) in current)
            if(!present.Contains(id))Rows.Children.Remove(node);
        for(int i=0;i<list.Count;i++)
        {
            var row=list[i];
            if(!current.TryGetValue(row.Id,out var presenter))
            {
                presenter=new ContentPresenter{ContentTemplate=(DataTemplate)FindResource("Work")};
                Rows.Children.Insert(i,presenter);
            }
            else if(Rows.Children.IndexOf(presenter)!=i)
            {
                Rows.Children.Remove(presenter);
                Rows.Children.Insert(i,presenter);
            }
            if(!Equals(presenter.Content,row))presenter.Content=row;
        }
    }
    void Error(string text)
    {
        Problem.Text=text;
        Problem.Visibility=text.Length==0?Visibility.Collapsed:Visibility.Visible;
    }
    internal async Task Fetch(bool sources)
    {
        if(reading || !IsLoaded)return;
        reading=true;
        Refresh.IsEnabled=false;
        try
        {
            if(sources){Error("");await model.LoadSourcesAsync();}
            if(model.CanSearch && IsLoaded)await model.ModelStatus();
            if(IsLoaded)Render();
        }
        catch(CoreError e){Error(e.Message);}
        catch(Exception){Error(TextOf("没有取得完整回执。请先核对来源状态。"));}
        finally {reading=false;Refresh.IsEnabled=true;}
    }
    async void RefreshPage(object sender,RoutedEventArgs e)=>await Fetch(true);
    void Finish(object sender,RoutedEventArgs e)=>Window.GetWindow(this)?.Close();
    void Settings(object sender,RoutedEventArgs e)=>owner.OpenIndexSettings();
    async void Manage(object sender,RoutedEventArgs e)=>await owner.OpenManagement();
    void Detach(object sender,RoutedEventArgs e)
    {
        if(sender is Button {DataContext:WorkCard {CanDetach:true,Source:{} source}})owner.OpenDetach(source);
    }
    async void RunJob(object sender,RoutedEventArgs e)
    {
        if(sender is not Button {DataContext:WorkCard job} || !IsLoaded)return;
        Error("");
        try
        {
            switch(job.Action)
            {
                case WorkAction.Pause when job.Operation==model.ScanOperation: model.PauseScan(); break;
                case WorkAction.Continue or WorkAction.Retry when job.Source!=null:
                    await model.LoadSourcesAsync();
                    if(!IsLoaded || model.Scanning)return;
                    await model.ResumeSourceAsync(job.Source);
                    break;
                case WorkAction.PauseIndex: await model.PauseObservedAsync(job.Index);break;
                case WorkAction.ResumeIndex when job.Index!=null: await model.ResumeIndexAsync(job.Index);break;
                case WorkAction.ReviewIndex: Settings(sender,e);return;
                case WorkAction.Manage: await owner.OpenManagement();return;
                default: Error(TextOf("任务已变化，请核对最新进度。"));break;
            }
            if(IsLoaded)Render();
        }
        catch(CoreError issue){Error(issue.Message);}
        catch(Exception){Error(TextOf("没有取得完整回执。请先核对来源状态。"));}
    }
}

public partial class MainWindow
{
    internal void OpenDetach(SourceItem item)=>ConfirmDetach(item);
    internal Task OpenManagement()=>RunAsync(ManageAsync);
    internal void OpenIndexSettings()=>SearchOptions(TaskButton,new RoutedEventArgs());
    public async Task ShowTasksAsync()
    {
        if(!Model.Local || !IsLoaded)return;
        CloseSidebar();
        var content=new TaskCenter(this);
        var pane=Sheet(TextOf("拾景 · 本机任务"),596,614,content);
        if(pane.IsLoaded)await content.Fetch(true);
    }
}
