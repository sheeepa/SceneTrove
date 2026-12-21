using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class SceneEditor : UserControl
{
    readonly Workspace model;
    Scene current;
    readonly ObservableCollection<Decision> rows;
    bool busy;
    public Estimate? LastEstimate { get; private set; }

    readonly PreviewCache cache;
    public SceneEditor(Workspace model,Scene scene,ObservableCollection<Decision> choices,PreviewCache previews)
    {
        this.model=model;
        current=scene;
        rows=choices;
        cache=previews;
        observedScope=model.Desk?.ScopeEpoch;
        InitializeComponent();
        Entries.ItemsSource=choices;
        Title.Text=scene.Title;
        Note.Text=scene.Note;
        Loaded+=(_,_)=>model.PropertyChanged+=Updated;
        Unloaded+=(_,_)=>model.PropertyChanged-=Updated;
        ShowState();
    }
    void Updated(object? sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName is nameof(model.Desk) or nameof(model.Online) or nameof(model.PendingRefresh) or nameof(model.Page) or nameof(model.Scanning) or nameof(model.PendingOperation))
        {
            RecheckAccess();
            if(LastReview!=null && (!model.CanInspect || Stale || model.PendingRefresh ||
                model.Desk?.ScopeEpoch!=reviewScope || model.Page?.CatalogRev!=reviewCatalog)) ClearStatic();
            if(!busy) ShowState();
        }
    }
    public bool ConfirmClose(Window owner)
    {
        if(busy){Feedback.Text=TextOf("请等本次操作结束。");return false;}
        return !Dirty || owner.ShowActivated && MessageBox.Show(owner,TextOf("放弃当前方案中尚未保存的改动？"),TextOf("关闭编辑"),
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    bool Dirty => current.Revision=="0" || current.Title!=Title.Text || current.Note!=Note.Text ||
        !current.Entries.SequenceEqual(rows.Select(r=>r.Save()));
    bool Stale => (model.Desk?.Scenes.FirstOrDefault(s=>s.SceneId==current.SceneId)?.Revision??"0")!=current.Revision;
    void ShowState()
    {
        if(!IsInitialized) return;
        ManifestState();
        int chosen=rows.Count(x=>x.Chosen);
        Counts.Text=Phrase($"确定 {chosen}  ·  备选 {rows.Count-chosen}  ·  篮中 {model.Desk?.Basket.Length??0}");
        Version.Text=current.Revision=="0"?TextOf("未保存草稿"):Phrase($"第 {current.Revision} 版");
        if(Dirty||Stale)
        {
            LastEstimate=null;
            ClearStatic();
            Headline.Text=TextOf("请保存当前版本后再预查");
            Report.Text="";
            Feedback.Text=Stale?TextOf("另一窗口已更新方案。当前编辑仍在本窗口，请核对后重新载入。"):TextOf("当前改动尚未保存");
        }
        CheckPlan.Visibility=SyntheticReview.Visibility=model.Demo?Visibility.Visible:Visibility.Collapsed;
        WorkshopScene.Visibility=model.CanProduce?Visibility.Visible:Visibility.Collapsed;
        WorkshopScene.IsEnabled=!busy && !Dirty && !Stale && chosen>0 && !model.PendingRefresh && rows.All(r=>!r.Chosen||r.Tile!=null);
        ReviewTarget.Visibility=model.CanInspect?Visibility.Visible:Visibility.Collapsed;
        ReviewTarget.IsEnabled=model.CanInspect && !busy && !Dirty && !Stale && chosen>0 && !model.PendingRefresh &&
            rows.All(r=>!r.Chosen || r.Tile!=null) && model.Desk!=null;
        ExportReview.IsEnabled=ReviewTarget.IsEnabled && model.CanSaveReport && LastReview!=null && reviewedDescriptor!=null;
        ShowTargets();
        ConfirmBar.IsEnabled=CommitCard.IsEnabled=!busy && !Stale && !Dirty;
        LoadPanel.IsEnabled=!busy && !Dirty && !Stale;
        if(model.CanInspect && model.PendingRefresh && !Dirty && !busy)Feedback.Text=TextOf("目录已变化，请更新列表后重新预查。");
        CheckPlan.IsEnabled=model.Demo && !busy && !Dirty && !Stale;
        bool missing=rows.Any(r=>r.Tile==null);
        Save.IsEnabled=!busy && Dirty && !Stale && !missing && model.Desk!=null && model.PendingOperation==null;
        if(missing)Feedback.Text=TextOf("当前来源已改变。已保留备注和顺序，请核对不可用项。");
        Save.Visibility=current.ProjectFile?Visibility.Collapsed:Visibility.Visible;
        Title.IsReadOnly=Note.IsReadOnly=current.ProjectFile;
        Title.IsEnabled=Note.IsEnabled=!busy;
        Entries.IsEnabled=!busy && !current.ProjectFile;
        if(current.ProjectFile){
            SceneHeading.Text=TextOf("工程文件交接");
            EntryAssets.Content=TextOf("查看原始工程文件");
            Counts.Text=TextOf("单文件  ·  须隔离核验");
            Version.Text=TextOf("已保存");
        }
        Fork.Visibility=Stale && Dirty && model.Local ?Visibility.Visible:Visibility.Collapsed;
        Fork.IsEnabled=!busy && !missing && model.Desk!=null && rows.All(x=>x.Entry.AssetId!=null);
        Reload.Visibility=Stale?Visibility.Visible:Visibility.Collapsed;
        Swap.Visibility=current.SceneId==Workspace.RainId && LastEstimate?.Status=="conflict" &&
            rows.Any(x=>x.Entry.AssetId=="b")?Visibility.Visible:Visibility.Collapsed;
        Swap.IsEnabled=!busy;
    }
    void Changed(object sender,RoutedEventArgs e)
    {
        if(sender is CheckBox box)box.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateSource();
        ShowState();
    }
    void Move(object sender,int delta)
    {
        int index=rows.IndexOf((Decision)((Button)sender).DataContext);
        if(index+delta >=0 && index+delta<rows.Count) rows.Move(index,index+delta);
        ShowState();
    }
    void Up(object sender,RoutedEventArgs e)=>Move(sender,-1);
    void Down(object sender,RoutedEventArgs e)=>Move(sender,1);
    async Task Execute(Func<Task> action)
    {
        if(busy)return;
        busy=true;
        ShowState();
        string? issue=null;
        try {await action();}
        catch(CoreError e){issue=e.Message;}
        catch(Exception){issue=TextOf("暂时无法确认结果，请核对连接和方案版本。");}
        finally
        {
            busy=false;
            ShowState();
            if(issue!=null && !Stale) Feedback.Text=issue;
        }
    }
    async Task SaveDraft()
    {
        var draft=current with {Title=Title.Text.Trim(),Note=Note.Text,Entries=rows.Select(r=>r.Save()).ToArray()};
        var outcome=await model.SceneAsync(draft);
        current=draft with {Revision=outcome.Revision};
        Title.Text=current.Title;
        Feedback.Text=Phrase($"已保存第 {current.Revision} 版。");
    }
    async Task Review()
    {
        var plan=await model.ReviewAsync(current);
        if(Stale || Dirty)return;
        LastEstimate=plan;
        var names=plan.Approved.Select(id=>rows.First(r=>r.Entry.AssetId==id).Name);
        Feedback.Text=Phrase($"第 {plan.Revision} 版确定项    {string.Join("  ·  ",names)}");
        Headline.Text=plan.Message;
        Report.Text=string.Join("\n",plan.Facts);
    }
    public Task SaveAsync() => Execute(SaveDraft);
    public Task ReviewAsync()=>Execute(Review);
    public Task SwapAsync()=>Execute(async()=>{
        if (LastEstimate?.Status!="conflict" || current.SceneId!=Workspace.RainId || Stale || Dirty) return;
        foreach(var row in rows)
        {
            if(row.Entry.AssetId=="a"){row.Chosen=false;row.Note=TextOf("备选 · 目标贴图冲突");}
            if(row.Entry.AssetId=="b"){row.Chosen=true;row.Note=TextOf("照明 · 高 3 米");}
        }
        Entries.Items.Refresh();
        await SaveDraft();
        await Review();
    });
    async void SaveClick(object sender,RoutedEventArgs e)=>await SaveAsync();
    async void ReviewClick(object sender,RoutedEventArgs e)=>await ReviewAsync();
    async void SwapClick(object sender,RoutedEventArgs e)=>await SwapAsync();
    async void ForkClick(object sender,RoutedEventArgs e)=>await Execute(async ()=>{
        if(!Stale || !Dirty || !model.Local)return;
        var id=Guid.NewGuid().ToString("N");
        var copy=current with {SceneId=id,Revision="0",Title=Title.Text.Trim(),Note=Note.Text,
            Entries=rows.Select((r,i)=>r.Save() with {EntryId=id+"-"+i}).ToArray()};
        var result=await model.SceneAsync(copy);
        current=copy with {Revision=result.Revision};
        var next=await model.DecisionsAsync(current);
        rows.Clear();foreach(var item in next)rows.Add(item);
        Feedback.Text=TextOf("已保留为新方案。原方案和其他窗口的更改都已保留。");
    });
    async void ReloadClick(object sender,RoutedEventArgs e)
    {
        if(Dirty && MessageBox.Show(TextOf("放弃本窗口未保存的修改，重新载入最新方案？"),TextOf("核对修改"),MessageBoxButton.OKCancel,
            MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
        await Execute(async()=>{
            await model.SyncDeskAsync();
            current=model.Desk!.Scenes.Single(s=>s.SceneId==current.SceneId);
            var latest=await model.DecisionsAsync(current);
            rows.Clear();foreach(var r in latest)rows.Add(r);
            Title.Text=current.Title;Note.Text=current.Note;Feedback.Text=TextOf("已重新载入。");
        });
    }
}

public partial class MainWindow
{
    public async Task<SceneEditor> EditorAsync(Scene scene)
    {
        var scope=Model.Desk?.ScopeEpoch;
        var choices=await Model.DecisionsAsync(scene);
        if(scope!=Model.Desk?.ScopeEpoch || scope==null)throw new CoreError("ScopeChanged",TextOf("来源已变化，请重新打开方案。"));
        var editor=new SceneEditor(Model,scene,choices,Cache);
        if(IsLoaded && Model.Online)Sheet(scene.ProjectFile?TextOf("拾景 · 工程文件交接"):TextOf("拾景 · 场景方案"),834,768,editor);
        return editor;
    }
    async void Demo(object sender,RoutedEventArgs e)
    {
        if(Model.Desk!=null) await RunAsync(()=>EditorAsync(Model.Example()));
    }
    async void SavedScene(object sender,RoutedEventArgs e)
    {
        if(sender is Button {DataContext:Scene scene})await RunAsync(()=>EditorAsync(scene));
    }
    async void NewScene(object sender,RoutedEventArgs e)
    {
        if(Model.Desk is not { Basket.Length: > 0 } desk){Model.Notify(TextOf("请先将物件加入选材篮。"));return;}
        if(desk.Unavailable>0){Model.Notify(TextOf("部分选材不可用，请核对原来源。"));return;}
        await RunAsync(()=>EditorAsync(Model.FromIds(desk.Basket)));
    }
    async void SelectionScene(object sender,RoutedEventArgs e)
    {
        if(Model.Selected.Count>0)await RunAsync(()=>EditorAsync(Model.FromIds(Model.Selected)));
    }
}
