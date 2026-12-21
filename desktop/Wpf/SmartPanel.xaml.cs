using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class SmartPanel : UserControl
{
    readonly Workspace model;
    readonly Action<bool> select;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(650)};
    bool pending;
    bool initial=true;
    SourceHealth[]? inventory;
    void DescribeBudget()
    {
        if(inventory==null || !IsLoaded)return;
        Budget.Text=Workspace.IndexBudget(inventory,Choice.SelectedIndex,Bake.IsChecked==true,
            (CaptionScope.SelectedItem as SourceChoice)?.Key);
    }
    async Task CountAsync()
    {
        try{
            inventory=await model.HealthAsync();
            DescribeBudget();
        }catch(Exception){if(IsLoaded)Budget.Text=TextOf("来源正在变化，开始前将重新核对数量与空间。");}
    }
    SearchState? shown;
    public SmartPanel(Workspace model,Action<bool> select)
    {
        this.model=model;
        this.select=select;
        InitializeComponent();
        if(model.CanManagePacks)while(Choice.Items.Count>1)Choice.Items.RemoveAt(Choice.Items.Count-1);
        Mode.SelectionChanged+=(_,_)=>Exclusion.Visibility=Mode.SelectedIndex>0?Visibility.Visible:Visibility.Collapsed;
        if(model.Intelligence is {Accepted:true})
        {
            Automatic.Visibility=Visibility.Visible;
            Automatic.IsChecked=model.AutomaticEnabled;
        }
        Mode.SelectedIndex=(model.UseSemantic?model.MatchMode:model.Intelligence?.Options.Ranking??model.MatchMode) switch {"deep"=>2,"fast"=>1,_=>0};
        Avoid.Text=model.Without;
        var labels=model.Sources.Where(s=>s.State=="active").Select(s=>new SourceChoice(s.SourceId,model.LabelFor(s.SourceId))).ToList();
        labels.Insert(0,new SourceChoice(null,TextOf("所有已链接的可用来源")));
        CaptionScope.ItemsSource=labels;
        CaptionScope.SelectedIndex=0;
        timer.Tick+=async (_,_)=>await Read();
        Loaded+=async (_,_)=>{timer.Start();await Read();await CountAsync();};
        Choice.SelectionChanged+=(_,_)=>DescribeBudget();
        CaptionScope.SelectionChanged+=(_,_)=>DescribeBudget();
        Unloaded+=(_,_)=>timer.Stop();
    }
    sealed record SourceChoice(string? Key,string Name);
    void Baking(object sender,RoutedEventArgs e)
    {
        BakeOptions.Visibility=Bake.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        DescribeBudget();
    }
    void ExpandIndex(object sender,RoutedEventArgs e)
    {
        if(Window.GetWindow(this) is {} owner && owner.IsLoaded)
            owner.Height=Math.Min(816,SystemParameters.WorkArea.Height);
    }
    async Task Read(string? command=null,int? config=null)
    {
        if(pending)return;
        pending=true;
        try
        {
            var s=await model.ModelStatus(command,config,command=="build" && Bake.IsChecked==true ? (CaptionScope.SelectedItem as SourceChoice)?.Key : null);
            if(!IsLoaded)return;
            shown=s;
            Stage.Text=Workspace.SearchStep(s);
            int setting=s.Saved?.Config??(model.Intelligence!=null && s.Phase=="idle"?model.Intelligence.Options.Recipe:s.Config);
            Automatic.IsChecked=model.AutomaticEnabled;
            Automatic.IsEnabled=!s.Running;
            if(initial && (setting & 15)>=1 && (setting & 15)<=Choice.Items.Count)
            {
                Choice.SelectedIndex=(setting & 15)-1;
                Bake.IsChecked=s.CanCaption && (setting & 16)!=0;
                Accelerate.IsChecked=s.Acceleration && (setting & 96)!=0;
                if(s.Saved?.Source is {} scope)
                    CaptionScope.SelectedItem=CaptionScope.Items.OfType<SourceChoice>().FirstOrDefault(x=>x.Key==scope);
            }
            Bake.Visibility=s.CanCaption?Visibility.Visible:Visibility.Collapsed;
            bool needBase=model.Intelligence!=null && (!s.Active.HasValue || s.Partial);
            Bake.IsEnabled=CaptionScope.IsEnabled=s.CanCaption && !s.Running && !needBase;
            if(needBase)Bake.IsChecked=false;
            if(initial && (!s.Active.HasValue || s.Running || model.Intelligence==null))IndexOptions.IsExpanded=true;
            initial=false;
            Accelerate.Visibility=s.Acceleration?Visibility.Visible:Visibility.Collapsed;
            Accelerate.IsEnabled=!s.Running && Choice.SelectedIndex==0;
            var current=(s.Active & 15) switch {1=>"EmbeddingGemma 2",2=>"Gemma + BGE",3=>"Gemma + BGE + DINOv2",4=>"SigLIP 2",_=>""};
            Active.Text=s.Active==null?TextOf("可按名称或路径查找"):Phrase($"{current}   ·   索引 {s.IndexRev}");
            if(s.Partial)Active.Text=current+"  ·  "+Workspace.SearchCoverage(s);
            if((s.Active & 16)==16)Active.Text+=TextOf("   ·   Qwen 识图");
            var count=Workspace.IndexCounts(s);
            Meter.Maximum=Math.Max(1,count.Total);
            Meter.IsIndeterminate=s.Running && count.Total==0;
            Meter.Visibility=s.Running?Visibility.Visible:Visibility.Collapsed;
            Meter.Value=count.Count;
            Progress.Text=s.Total==0?TextOf("准备好来源后，可建立索引。"):
                Phrase($"{s.Assets:N0} 件物件   ·   {s.Previews:N0} 张预览   ·   {s.Done:N0} / {s.Total:N0} 条特征\n本次计算 {s.Inferred:N0}   ·   复用 {s.Reused:N0}");
            if(s.Previews<s.Assets)Progress.Text+=Phrase($"    ·    {s.Assets-s.Previews:N0} 件缺图");
            if((s.Config & 16)==16)Progress.Text+=Phrase($"\n可用描述 {s.Captioned:N0}   ·   新识别 {s.Generated:N0}   ·   失败 {s.Failures:N0}");
            if(s.Running && (s.Config & 96)!=0)Progress.Text+=TextOf("\n独显仅用于生成特征，遇到 UE 活动将暂停");
            if(s.Phase=="captions")Progress.Text=Workspace.IndexSummary(s);
            if(s.Running && model.IndexEstimate.Length>0)Progress.Text+="  ·  "+model.IndexEstimate;
            if(s.Phase=="checking")Progress.Text=Phrase($"已核对 {s.CheckedFiles:N0} 个本机文件。首次读取可能需要几分钟。");
            if(!s.Running && s.Saved is {} saved)
                Progress.Text+=Phrase($"\n上次保存点   ·   {saved.Vectors:N0} 条特征   ·   {saved.Captions:N0} 条已核对描述");
            Build.Content=s.Saved!=null || s.Phase is "paused" or "failed"?TextOf("继续建立索引"):TextOf("建立或更新索引");
            Choice.IsEnabled=!s.Running;
            bool lowSpace=model.CanManagePacks && model.Storage() is {} volume && volume.Free<80L*1024*1024*1024;
            Build.IsEnabled=!lowSpace && !s.Running && !model.Scanning && !model.Sources.Any(x=>x.CanContinue || x.Phase=="scanning") && (Bake.IsChecked!=true || CaptionScope.SelectedIndex>=0);
            Pause.IsEnabled=s.Running && s.Phase is not ("pausing" or "activating");
            Off.IsEnabled=!s.Running && s.Phase is not ("disabled" or "idle");
            Undo.IsEnabled=!s.Running && s.Previous.HasValue;
            Undo.Content=s.PriorChanged?TextOf("按当前范围恢复上一版"):TextOf("回到上一版索引");
            Undo.ToolTip=TextOf("只使用当前授权下仍有效的派生数据，不恢复已经移除的物件。缺少所需特征时请重新建库。");
            Use.IsEnabled=s.Active.HasValue;
            Feedback.Text=model.Sources.Any(x=>x.CanContinue)?TextOf("请先继续处理已暂停的来源，或解除该目录的链接。"):
                lowSpace?TextOf("当前磁盘不足 80 GiB。建立索引还需额外工作空间，名称查找仍可用。"):
                s.Phase=="paused" && s.Fault=="Busy"?TextOf("已暂停并释放独显。请在编辑器和编译任务结束、资源充足后继续。"):
                s.Running?TextOf("任务在本机执行。退出拾景后，重新选择相同方案可复用已完成的批次。"):
                needBase && s.CanCaption?TextOf("先建立基础索引。自动建库开启时，图片说明将在基础索引就绪后补充。"):
                s.Active!=null?TextOf("相关性仍在评测中。选材前请核对主体和实际属性。"):"";
        }
        catch(CoreError e){Feedback.Text=e.Message;}
        catch(Exception){Feedback.Text=TextOf("暂时无法取得进度，请检查本机核心。");Use.IsEnabled=false;}
        finally{pending=false;}
    }
    async void AutoChanged(object sender,RoutedEventArgs e)
    {
        model.SetAutomatic(Automatic.IsChecked==true);
        if(model.AutomaticEnabled)await model.AdvanceAutomaticAsync();
        await Read();
    }
    async void Start(object sender,RoutedEventArgs e)=>await Read("build",Choice.SelectedIndex+1+(Bake.IsChecked==true?16:0)+
        (Choice.SelectedIndex==0 && Accelerate.IsVisible && Accelerate.IsChecked==true?32:0));
    async void Hold(object sender,RoutedEventArgs e)
    {
        try {await model.PauseObservedAsync(shown);await Read();}
        catch(CoreError error){Feedback.Text=error.Message;}
        catch(Exception){Feedback.Text=TextOf("任务已变化，请核对最新进度。");}
    }
    async void Rollback(object sender,RoutedEventArgs e)=>await Read("rollback");
    async void Disable(object sender,RoutedEventArgs e)=>await Read("disable");
    void Semantic(object sender,RoutedEventArgs e)
    {
        model.ChooseSearch(true,Mode.SelectedIndex switch {1=>"fast",2=>"deep",_=>"raw"},
            Mode.SelectedIndex==0?"":Avoid.Text.Trim());
        select(true);
    }
    void Exact(object sender,RoutedEventArgs e)=>select(false);
}

public partial class MainWindow
{
    async void DisplayCaption()
    {
        AIFields.Text="";
        AIGroup.Visibility=AIFields.Visibility=Visibility.Collapsed;
        if(!Model.CanSearch || Model.Detail?.Item.AssetId is not {} id)return;
        var detail=Model.Detail;
        try{
            var reason=Model.MatchReason(id);
            var caption=await Model.CaptionAsync(id);
            var text=string.Join("\n\n",new[]{reason,caption}.Where(x=>x.Length>0));
            if(!ReferenceEquals(Model.Detail,detail) || text.Length==0 || !Model.CanSearch)return;
            AIFields.Text=text;
            AIGroup.Visibility=AIFields.Visibility=Visibility.Visible;
        }
        catch(Exception) { /* Names, real package facts and manual corrections remain available. */ }
    }
    async void SearchOptions(object sender,RoutedEventArgs e)
    {
        if(Model.Intelligence is {Accepted:false}){await OfferIntelligenceAsync();return;}
        if(!Model.CanSearch && Model.CanManagePacks){ShowComponents();return;}
        if(!Model.CanSearch){Model.Notify(TextOf("本机搜索组件未安装或无法核验，名称与属性仍可使用。"));return;}
        var panel=new SmartPanel(Model,async enabled=>{
            Panel?.Close();
            await RunAsync(async ()=>{
                if(!enabled) Model.ChooseSearch(false);
                if(Model.HasPicture)
                {
                    if(!enabled)await RemovePicture();
                    else await Model.RefilterPictureAsync(Model.Filter with
                         {Name=Query.Text.Trim(),Mode=Model.MatchMode,Without=Model.Without});
                    return;
                }
                if(Model.KeptModifier!=null){Query.Focus();return;}
                Query.Focus();
                if(!string.IsNullOrWhiteSpace(Query.Text))
                    await Navigate((PackRegion.IsVisible ? new Search("",[]) : Model.Filter) with {
                        Name=Query.Text.Trim(),Description=enabled});
            });
        });
        if(Model.CanManagePacks)
        {
            panel.ManageComponents.Visibility=Visibility.Visible;
            panel.ManageComponents.Click+=(_,_)=>{Panel?.Close(); ShowComponents();};
        }
        panel.ByImage.Visibility=Visible(Model.SupportsPictures);
        panel.ByImage.Click+=(_,_)=>PictureOptions(null);
        panel.DiscardImage.Visibility=Visible(Model.HasPicture);
        panel.DiscardImage.Click+=async (_,_)=>{ Panel?.Close(); await RunAsync(RemovePicture); };
        var window=Sheet(TextOf("拾景 · 智能搜索"),IsEnglish?648:578,IsEnglish?602:548,panel);
        if(sender!=SmartButton)
        {
            panel.IndexOptions.IsExpanded=true;
            window.Height=Math.Min(816,SystemParameters.WorkArea.Height);
        }
    }
    void ShowSearchMode()
    {
        var enabled=Model.UseSemantic && Model.CanSearch;
        SmartButton.Visibility=Visible(Model.Local);
        SmartButton.Content=!PackRegion.IsVisible && Model.HasPicture?TextOf("图搜 ▾"):enabled && Model.Intelligence!=null && Model.MatchMode=="fast"?
            TextOf("智能搜索 ▾"):enabled?(Model.MatchMode switch {"fast"=>TextOf("快速 ▾"),"deep"=>TextOf("深度 ▾"),_=>TextOf("描述 ▾")}):TextOf("名称路径 ▾");
        SearchHint.Text=PackRegion.IsVisible?TextOf("在全部物件中搜索"):Model.HasPicture?TextOf("输入改款要求，按 Enter 重算"):enabled?(Model.Without.Length>0?TextOf("描述想找的物件   ·   已设排除条件"):TextOf("描述想找的物件   /")):TextOf("按名称或路径查找   /");
        Query.ToolTip=Model.HasPicture?TextOf("直接修改要求并按 Enter。清除文字只看图，移除图后保留文字。"):enabled?TextOf("本机实验 · 输入外观或用途，按回车搜索。类型和尺寸在筛选中明确指定。")+
            (Model.Without.Length>0?TextOf("\n排除描述    ")+Model.Without:""):TextOf("按文件名或相对路径查找。类型、尺寸和部件条件在筛选中设置。");
        System.Windows.Automation.AutomationProperties.SetName(Query,Model.HasPicture?TextOf("参考图修改要求"):enabled?TextOf("按描述搜索物件"):TextOf("搜索物件名称或路径"));
    }
}
