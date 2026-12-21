using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    public event Action? Another;
    public Window? Panel { get; private set; }
    void OpenAnother(object sender,RoutedEventArgs e) => Another?.Invoke();
    void GoForward(object sender,RoutedEventArgs e) => Forward();
    static Visibility Visible(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;

    bool deferred;
    void SkipWelcome(object sender,RoutedEventArgs e) { deferred=true; UpdateTools(); }
    void OpenDemo(object sender,RoutedEventArgs e)
    {
        try
        {
            using var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                System.IO.Path.Combine(AppContext.BaseDirectory,"Shijing.Wpf.exe"),"--demo") {UseShellExecute=false});
        }
        catch(Exception) {Model.Notify(TextOf("演示程序不可用，请核对安装目录。"));}
    }
    async void ReviewFile(object sender,RoutedEventArgs e)
    {
        await RunAsync(async ()=>await EditorAsync(await Model.SaveProjectFileAsync()));
    }
    void UpdateTools()
    {
        ShowSearchMode();
        SyncIntent();
        WorkshopButton.Visibility=Visible(Model.CanProduce);
        ComponentButton.Visibility=Visible(Model.CanManagePacks);
        ImportLog.Visibility=Visible(Model.CanImport);
        FileReview.Visibility=Visible(Model.FileTransferAvailable);
        FileReview.IsEnabled=Model.Online && !Model.Saving && !Model.PendingRefresh;
        PacksButton.Visibility=Visible(Model.Local);
        FindSimilar.Visibility=Visible(Model.SupportsPictures && Model.Detail?.Evidence.Any(v=>v is "embedded" or "simplified" or "rendered" or "decoded" or "mapped")==true
            && Model.Detail?.Item.Kind is "staticMesh" or "blueprint" or "model" or "image");
        PinCurrent.Visibility=Visible(Model.Local && Model.Detail?.Evidence.Any(v=>v is "embedded" or "simplified" or "rendered" or "decoded" or "mapped")==true);
        ViewSwitch.Visibility=Visible(Model.Local);
        ViewSwitch.Content=Model.ProjectView?TextOf("返回选材视图"):TextOf("查看工程文件");
        var desk=Model.Desk;
        var view=Model.Filter;
        var selected=Model.Selected.Count;
        var active=Model.Online && desk!=null && !Model.Saving && Model.PendingOperation==null;
        var basket=view.Collection=="basket";
        var favorites=view.Collection=="favorites";
        var packs=PackRegion.Visibility==Visibility.Visible;
        var available=Model.Folders.Sum(x=>(long)x.Count);
        BasketButton.Badge=(desk?.Basket.Length??0).ToString("N0");
        FavoritesButton.Badge=(desk?.Favorites.Length??0).ToString("N0");
        PacksButton.Badge=Model.Local?Model.Sources.Sum(s=>s.PackCount).ToString("N0"):null;
        AllButton.Badge=Model.ProjectView?null:(Model.Local?Model.Sources.Sum(s=>(long)s.Selectable):available).ToString("N0");
        PacksButton.Active=packs;
        ViewSwitch.Active=!packs && Model.ProjectView;
        AllButton.Active=!packs && !Model.ProjectView && view.SourceIds.Length==0 && view.Collection==null;
        FavoritesButton.Active=!packs && favorites;
        BasketButton.Active=!packs && basket;
        NewPlan.Badge=(desk?.Scenes.Count(s=>!s.ProjectFile)??0).ToString("N0");
        CountStatus.Visibility=Visible(selected>0);
        Actions.Visibility=Visible((selected>0 || basket && desk?.Basket.Length>0) &&
            !(selected==1 && Model.Detail?.Item is {} inspected && Model.Selected.Contains(inspected.AssetId)));
        BatchCount.Text=selected>0?Phrase($"已选 {selected} 件"):"";
        BatchCount.Visibility=AddSelected.Visibility=BuildScene.Visibility=ClearSelection.Visibility=Visible(selected>0);
        Compare.Visibility=Visible(selected>0 || basket && desk?.Basket.Length>0);
        int changes=desk==null?0:Model.Selected.Except(desk.Basket).Count();
        AddSelected.Content=changes==0?TextOf("已在选材篮"):Phrase($"加入选材篮  {changes}");
        Compare.Content=Phrase($"对比  {(selected>0?selected:desk?.Basket.Length??0)}");
        ViewTitle.Text=view.Collection switch
        {
            "basket"=>TextOf("选材篮"),"favorites"=>TextOf("收藏"),_=>view.SourceIds.Length==0?Model.ProjectView?TextOf("工程文件"):TextOf("全部物件"):
                (view.Pack?.Name??Model.LabelFor(view.SourceIds[0]))+(view.Folder==null?"":" / "+view.Folder.TrimEnd('/').Split('/').Last())
        };
        ViewTitle.ToolTip=view.Folder??ViewTitle.Text;
        Widen.Visibility=Visible(Model.Local && (view.SourceIds.Length>0 || view.Collection!=null));
        TaskButton.ToolTip=Model.Local?TextOf("查看当前任务与来源进度"):TextOf("查看示例缩略图任务");
        FilterButton.Active=view.HasFilters();
        FilterButton.ToolTip=string.Join("  ·  ",new[]{view.Kind==null?null:Tile.TypeName(view.Kind),
            view.MaxHeightMm is {} h?Phrase($"{(view.HeightExclusive?"<":"≤")} {h} 毫米"):null,
            view.ExcludeParts?TextOf("排除独立部件"):null,
            view.ExcludeIds is {Length:>0} excluded?Phrase($"已排除 {excluded.Length} 件"):null,
            view.Without.Length>0?TextOf("已设排除描述"):null}.Where(x=>x!=null));
        if(FilterButton.ToolTip is "")FilterButton.ToolTip=TextOf("筛选类型、最大高度与完整性");
        Previous.Visibility=Next.Visibility=Visible(Model.Page?.Total>60);
        Saved.ItemsSource=desk?.Scenes.Where(s=>s.SceneId!=Workspace.RainId && !s.ProjectFile).ToArray();
        FileTickets.ItemsSource=desk?.Scenes.Where(s=>s.ProjectFile).Reverse().ToArray();
        FileGroup.Visibility=Visible(Model.CanUseTargets && FileTickets.Items.Count!=0);
        DemoScene.Content=desk?.Scenes.FirstOrDefault(s=>s.SceneId==Workspace.RainId) is {} example
             ? Phrase($"3    继续方案 · 第 {example.Revision} 版") : TextOf("3    组方案并预查");
        Guide.Visibility=DemoLink.Visibility=Visible(Model.Demo);
        RefreshActivity();
        AddSource.IsEnabled=!Model.Scanning;
        LinkFirst.IsEnabled=!Model.Scanning;
        Diagnostics.Visibility=Manage.Visibility=AddSource.Visibility=Visible(Model.Local);
#if SHIJING_PUBLIC_BETA
        SeparateDemo.Visibility=WelcomeDemo.Visibility=Visibility.Collapsed;
#else
        SeparateDemo.Visibility=Visible(Model.Local);
#endif
        Edition.Text=Model.Demo?TextOf("演示"):TextOf("资产库");
        LibraryLabel.Text=Model.Demo?TextOf("合成资料库"):TextOf("我的资料库");
        Title=Model.Demo?TextOf("拾景  ·  演示"):TextOf("拾景  ·  本机资产库");
        var start=Model.Local && Model.Page?.Total==0 && !deferred && !Model.Scanning &&
            !basket && !favorites && view.Name=="" && view.SourceIds.Length==0 &&
            view.MaxHeightMm==null && view.Kind==null && !view.ExcludeParts && Model.Sources.All(s=>s.State=="disabled");
        Welcome.Visibility=Visible(start);
        AddSource.Visibility=Visible(Model.Local && !start);
        var unfiltered=Model.Local && !basket && !favorites && view.Name=="" && view.SourceIds.Length==0 &&
            view.MaxHeightMm==null && view.Kind==null && !view.ExcludeParts &&
            view.ExcludeIds is not {Length:>0};
        ResultCount.Visibility=Visible(!(unfiltered && Model.Page?.Total==0));
        GoAll.Visibility=Visible(!start && (basket || favorites || view.SourceIds.Length>0) && !Model.HasPicture);
        EmptyWorkHelp.Visibility=Visible(unfiltered && !start && Model.Sources.Any(s=>s.CanContinue) && !Model.Scanning);
        Empty.Visibility=Visible(Model.Page?.Total==0);
        EmptyReason.Text=start?TextOf("链接第一个资产包"):Model.PendingFilterReason is {} pending?
            pending+(view.ExcludeParts?TextOf("。可清除筛选，在详情中点「更正标注」。"):TextOf("。可清除高度上限再查看。")):
            Model.Page?.Coverage switch {
            "Insufficient"=>TextOf("匹配证据不足，请调整描述或筛选条件"),
            "Partial"=>TextOf("本次候选中没有可确认的匹配"),
            "Rejected"=>TextOf("候选均未通过核验"),
            "EmptyScope"=>TextOf("当前范围没有符合筛选条件的物件"),
            "Fallback"=>TextOf("智能检索不可用，名称与路径未匹配"),
            _ when Model.Page?.Unknown>0=>TextOf("当前证据不足，请调整条件"),
            _ when basket && desk?.Basket.Length==0=>TextOf("选材篮为空"),
            _ when favorites && desk?.Favorites.Length==0=>TextOf("还没有收藏"),
            _=>TextOf("没有符合条件的物件")
        };
        AddSelected.IsEnabled=active && changes>0;
        BuildScene.IsEnabled=active && selected>0;
        ClearBasket.Visibility=Visible(basket);
        if(Model.Local && Model.Sources.Any(s=>s.State!="disabled") && selected==0 && Model.Page is {Total:0,Coverage:"NameOnly"} &&
            !view.Description && view.ExcludeIds is not {Length:>0} && view.Name=="" &&
            !basket && !favorites && view.MaxHeightMm==null && view.Kind==null && !view.ExcludeParts)
            EmptyReason.Text=Model.Scanning?TextOf("正在读取物件，可先查看工程文件"):
                Model.Sources.Any(s=>s.CanContinue)?TextOf("处理尚未完成，可从上方继续。"):TextOf("没有可选物件。旧版资料可在「资料库健康」补齐包信息，也可查看工程文件。");
        ClearBasket.IsEnabled=active && desk!.Basket.Length>0;
        Compare.IsEnabled=active && (selected>0?selected:desk!.Basket.Length) is >=2 and <=4;
        UpdateInspector(active);
        SelectionControls(desk,active,basket);
        if (!Model.Online && Panel?.Content is not Border {Child:SceneEditor})Panel?.Close();
        else if(Model.Online)ShowQueryError();
    }

    static string PackageSummary(PackageInfo p)
    {
        if(p.Representation!=null)return Workspace.GeometryText(p);
        var mount=p.Mount switch
        {
            "relative"=>TextOf("相对路径推导"),"matched"=>TextOf("路径与包头一致"),"ambiguous"=>TextOf("多个挂载候选"),
            "declared"=>TextOf("仅包头声明"),"conflict"=>TextOf("路径与包头冲突"),_=>TextOf("挂载待核对")
        };
        var certainty=p.Status switch
        {
            "levelOwned"=>TextOf("关卡所有的外部对象"),"matched"=>TextOf("导出与注册一致"),"objectMismatch"=>TextOf("对象名待核对"),"classConflict"=>TextOf("类声明冲突"),
            "incompleteRegistry"=>TextOf("注册信息不完整"),"incompleteTables"=>TextOf("对象表不完整"),
            "sourceChanged"=>TextOf("源件变化"),_=>TextOf("包头暂不支持")
        };
        var version=p.Engine.Length==0?TextOf("版本未知"):"UE "+p.Engine;
        var parent=p.Tags.GetValueOrDefault("ParentClass","");
        var blueprint=parent==""?"":Phrase($"\n父类    {parent}\n独立网格引用 {p.Meshes.Length}  ·  {(p.Scripted?TextOf("含脚本线索"):TextOf("脚本未核实"))}");
        return Phrase($"{Workspace.GeometryText(p)}\n{version}    ·    {certainty}\n{p.Registered}\n{mount}\n{p.Candidate}\n名称 {p.Names}   导入 {p.Imports}   导出 {p.Exports}\n硬引用 {p.Hard.Length}   软引用 {p.Soft.Length}{blueprint}");
    }
    async Task Navigate(Search filter,bool preservePicture=false)
    {
        CloseSidebar();
        HidePacks();
        if(preservePicture && filter.Reference!=null)
        {
            await Model.RefilterPictureAsync(filter);
            UpdateTools();
            return;
        }
        Query.Text=filter.Name;
        filter=filter with {Reference=null};
        if(filter.Description && Model.CanSearch)
            filter=filter with {Mode=Model.MatchMode,Without=Model.Without};
        await Model.SearchAsync(filter);
        UpdateTools();
    }
    async void ClearQuery(object sender,RoutedEventArgs e)
    {
        Query.Clear();
        if(!PackRegion.IsVisible)
        {
            var prior=Model.Page?.ListId;
            await RunAsync(()=>Navigate(Model.Filter with {Name="",Description=Model.HasPicture},true));
            Model.RememberQueryClear(prior);
        }
        Query.Focus();
    }
    async void All(object sender,RoutedEventArgs e)
    {
        CloseSidebar();HidePacks();Query.Clear();
        await RunAsync(async()=>{
            var changed=Model.ProjectView;
            await Model.SearchAsync(new("",[]),project:false);
            if(changed)await Model.LoadTreeAsync();
        });
    }
    async void WidenSearch(object sender,RoutedEventArgs e)
    {
        await RunAsync(()=>Model.RemoveConditionAsync(ConditionKind.Source));
    }
    async void Favorites(object sender,RoutedEventArgs e) =>
        await RunAsync(()=>Navigate(new("",[],Collection:"favorites")));
    async void Basket(object sender,RoutedEventArgs e) =>
        await RunAsync(()=>Navigate(new("",[],Collection:"basket")));
    async void ExpandedFolder(object sender,RoutedEventArgs e)
    {
        if (e.OriginalSource is TreeViewItem {DataContext:Branch b}) await RunAsync(()=>Model.ExpandAsync(b));
    }
    async void SwitchView(object sender,RoutedEventArgs e)
    {
        CloseSidebar();
        HidePacks();
        Query.Clear();
        await RunAsync(Model.ToggleProjectAsync);
    }
    async void Folder(object sender,RoutedEventArgs e)
    {
        if (sender is Button { DataContext:Branch branch })
        {
            CloseSidebar();
            if(PackRegion.IsVisible)
                await RunAsync(()=>Navigate(new("",[branch.SourceId],Folder:branch.Folder)));
            else
                await RunAsync(()=>Model.ChangeConditionsAsync(Model.Filter with
                    {SourceIds=[branch.SourceId],Folder=branch.Folder,Collection=null,Ids=null}));
        }
    }
    public Task LightsAsync() => Navigate(new(Workspace.Prompt,[],Description:true));
    async void FindLights(object sender,RoutedEventArgs e) => await RunAsync(LightsAsync);
    async void AddSelection(object sender,RoutedEventArgs e)
    {
        if(Model.Desk==null)return;
        await RunAsync(()=>Model.AddAsync(Model.Selected));
    }
    void Unselect(object sender,RoutedEventArgs e)
    {
        Multiple.Active=false;
        Model.CloseDetail();
        Model.ClearSelection();
    }
    async void Star(object sender,RoutedEventArgs e)
    {
        if(Model.Desk is {} d && Model.Detail?.Item.AssetId is {} id)
            await RunAsync(()=>Model.FavoriteAsync(id,!d.Favorites.Contains(id)));
    }
    async void ToggleBasket(object sender,RoutedEventArgs e)
    {
        if(Model.Desk is {} d && Model.Detail?.Item.AssetId is {} id)
            await RunAsync(()=>d.Basket.Contains(id)?Model.RemoveAsync(id):Model.AddAsync([id]));
    }
    void ClearDraft(object sender,RoutedEventArgs e)=>AskRemove(true);
    void Help(object sender,RoutedEventArgs e)
    {
        var body=new StackPanel();
        var version=System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(MainWindow).Assembly.Location)
            .ProductVersion?.Split('+')[0]??"";
#if SHIJING_PUBLIC_BETA
        if(Model.Local)
        {
            try {Sheet(TextOf("拾景 · 帮助"),704,685,new OfflineHelp(version));}
            catch(System.IO.InvalidDataException){Model.Notify(TextOf("帮助文件暂不可用。请查看程序旁的「使用与回退.md」和 Notices 目录。"));}
            return;
        }
#endif
        var title=Text(TextOf("拾景  ·  ")+(Model.Local?TextOf("Public Beta 1 · 本地候选"):TextOf("独立演示")),21);
        title.FontWeight=FontWeights.SemiBold;
        body.Children.Add(title);
        var edition=Text(version+"    Windows x64",13);
        edition.Foreground=(Brush)FindResource("Accent");
        body.Children.Add(edition);
        void Section(string heading,string text)
        {
            var label=Text(heading,16);
            label.FontWeight=FontWeights.SemiBold;
            label.Margin=new Thickness(5,16,5,0);
            body.Children.Add(label);
            var note=Text(text);
            note.LineHeight=23;
            note.Foreground=(Brush)FindResource("Subtle");
            body.Children.Add(note);
        }
        if(Model.Local){
            Section(TextOf("从目录开始"),TextOf("只链接你选择的目录。原始素材只读，在「管理来源与备份」查看 LibraryData 位置。索引、收藏和方案保存在这里。切换版本前请单独备份资料。"));
            Section(TextOf("查找与选材"),Model.CanSearch?
                TextOf("默认按名称或相对路径查找。打开智能搜索建立索引后，可选文字描述、以图查找和改款。需要限制目录、类型、尺寸或具体物件时请使用筛选。候选和识图结果需要人工核对。"):
                TextOf("在搜索框输入名称或相对路径，用筛选限制类型和尺寸。当前组件不支持智能检索，浏览和选材仍然可用。"));
            Section(TextOf("UE 工程边界"),Model.CanImport?
                TextOf("选中确定项并保存方案，预查后可确认导入由本版新建的隔离工程。已有工程只可静态检查。请关闭编辑器后再写入或撤回。加载和定位需要另行核验的受限宿主。"):
                TextOf("可选择已有工程静态预查依赖。此版本不写入工程，也不安装插件。"));
        }else{
            Section(TextOf("演示资料"),TextOf("演示使用合成物件，收藏、篮子和方案单独保存在 TrialData。预查仅用于体验，不会写入 UE 工程。"));
        }
        Section(TextOf("键盘和多选"),TextOf("/ 或 Ctrl+F    查找　　 Alt+左右    前进或返回\n左右键    切换物件　　 Esc    关闭详情或面板\nCtrl+单击    加选或取消　　 Shift+单击    连选\nCtrl+A    选择已载入物件"));
        body.Children.Add(Text(TextOf("关闭主窗口会同时关闭其余所属窗口。"),13));
        var pane=Sheet(TextOf("拾景 · 帮助"),550,680,body);
        var finish=ActionButton(TextOf("关闭"),(_,_)=>pane.Close());
        finish.HorizontalAlignment=HorizontalAlignment.Right;
        body.Children.Add(finish);
    }
}
