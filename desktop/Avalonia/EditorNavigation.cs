using Avalonia.Controls;
using Avalonia.Interactivity;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class StudioWindow
{
    EditorProject[] editorList=[];
    bool pollingEditors;
    IEditorNavigation NavigationService=>Model.Desk.Editors??throw new ReadFailure("not_available");

    void UpdateEditorBar()
    {
        var current=Model.Desk.Filter.EditorSession;
        var active=editorList.FirstOrDefault(e=>e.Id==current);
        EditorSelector.Content=active!=null?"UE · "+active.Name+" · "+active.Hint+" ▾":
            current!=null?Say("UE · 已断开 ▾","UE · Offline ▾"):
            editorList.Length>0?Say($"UE · {editorList.Length} 个工程 ▾",$"UE · {editorList.Length} connected ▾"):
            Say("UE · 连接 ▾","UE · Connect ▾");
        ToolTip.SetTip(EditorSelector,Say("切换 UE 工程搜索范围或选择 Bridge 交换目录",
            "Switch UE project search scope or choose a Bridge exchange folder"));
        LocateInUe.IsVisible=editorList.Length>0;
        ToolTip.SetTip(LocateInUe,Say("在 UE 内容浏览器中定位   Alt+B","Locate in UE Content Browser   Alt+B"));
    }

    internal async Task SelectEditorAsync(EditorProject? project)
    {
        Model.CancelSearch();
        Model.CloseInspector();
        await Model.Gallery.EditorAsync(project);
        ResetPosition();
        QueryBox.Focus();
    }

    void EditorMenu(object? sender,RoutedEventArgs e)=>Run(async ()=>
    {
        editorList=await NavigationService.ConnectedAsync(default);
        UpdateEditorBar();
        var entries=new List<Control>();
        void Add(string label,Func<Task> run)
        {
            var item=new MenuItem {Header=label};
            item.Click+=(_,_)=>Run(run);
            entries.Add(item);
        }
        Add(Say("全部已链接来源","All linked sources"),()=>SelectEditorAsync(null));
        foreach(var project in editorList)
            Add((Model.Desk.Filter.EditorSession==project.Id?"✓  ":"")+project.Name+"   ·   "+project.Hint,
                ()=>SelectEditorAsync(project));
        entries.Add(new Separator());
        Add(Say("连接 UE 交换目录…","Connect UE exchange folder…"),ConnectEditorAsync);
        if(NavigationService.Listening)Add(Say("停止工程定位","Stop project navigation"),async ()=>
        {
            NavigationService.StopWatching();
            editorList=[];
            await ClearDisconnectedAsync();
            UpdateEditorBar();
        });
        EditorSelector.ContextMenu=new ContextMenu {ItemsSource=entries};
        EditorSelector.ContextMenu.Open(EditorSelector);
    });

    async Task ConnectEditorAsync()
    {
        var title=Say("连接 Unreal Editor","Connect Unreal Editor");
        if(!await Dialogs.AskAsync(this,title,Say(
            "在 UE 中运行 SceneTrove.Connect，选择独立的交换目录。下一步选择同一目录。只连接本库已链接的工程或 Content 文件夹。本次会话允许双向定位，不导入文件。",
            "Run SceneTrove.Connect in UE, then choose the same private exchange folder here. Link the project or its Content folder in this library first. Navigation does not import files."),
            Say("选择交换目录","Choose exchange folder")))return;
        var path=await Dialogs.FolderAsync(this,title);
        if(path==null)return;
        NavigationService.Watch(path);
        editorList=await NavigationService.ConnectedAsync(default);
        UpdateEditorBar();
        if(editorList.Length==1)await SelectEditorAsync(editorList[0]);
        else Model.Inform(editorList.Length==0?
            Say("正在等待连接。请核对新版 Bridge、已链接来源和交换目录。","Waiting for a compatible Bridge, linked source and exchange folder."):
            Say("从下方 UE 菜单选择要搜索的工程。","Choose a project from the UE menu below."));
    }

    async Task ClearDisconnectedAsync()
    {
        if(Model.Desk.Filter.EditorSession is not {} key || editorList.Any(p=>p.Id==key))return;
        if(Model.Desk.Page!=null || Model.Desk.Anchor!=null)
        {
            Model.CancelSearch();
            Model.CloseInspector();
            Model.Desk.ClearSelection();
            await Model.Desk.SearchAsync(new("",[],Ids:[],EditorSession:key),false,project:false);
        }
    }

    internal async Task PollEditorsAsync()
    {
        var nav=Model.Desk.Editors;
        if(nav==null || !nav.Listening || pollingEditors || stopped || closing ||
            Model.Loading || !Model.Desk.Online || Model.Desk.Scanning)return;
        pollingEditors=true;
        try
        {
            editorList=await nav.ConnectedAsync(default);
            if(stopped || closing)return;
            UpdateEditorBar();
            await ClearDisconnectedAsync();
            if(!IsEnabled || await nav.IncomingAsync(default) is not {} focus)return;
            bool accepted=false;
            try {await RevealAsync(focus,default);accepted=true;}
            finally {nav.Acknowledge(focus,accepted);}
        }
        catch(OperationCanceledException){}
        catch(Exception)
        {
            if(!stopped && !closing)Model.Inform(Say("UE 定位已停止。请核对连接、资产和扫描状态。",
                "UE navigation stopped. Check connection, asset and scan state."));
        }
        finally {pollingEditors=false;}
    }

    internal async Task RevealAsync(EditorFocus focus,CancellationToken ct)
    {
        var nav=NavigationService;
        var desk=Model.Desk;
        if(focus.Asset.LibraryId!=Model.LibraryId || stopped || closing || !IsEnabled)throw new ReadFailure("not_available");
        var project=await nav.ScopeAsync(focus.Session,null,ct);
        if(!project.Members.Any(r=>r.Asset==focus.Asset && r.Pack==focus.Pack))throw new ReadFailure("stale_snapshot");
        var asset=await desk.PackMemberAsync(focus.Asset.AssetId,focus.Asset.Revision,ct);
        var pack=(await desk.ReadPacksAsync()).Items.Single(p=>p.PackId==focus.Pack.PackId &&
            p.SourceId==focus.Pack.SourceId && p.Generation==focus.Pack.Generation && !p.Hidden && !p.Paused);
        PrimaryView? primary=null;
        if(focus.ShowPack && Model.Products!=null)
            primary=await Model.Products.ReadAsync(focus.Asset,ct);
        ct.ThrowIfCancellationRequested();
        nav.Check(focus.Session);
        Model.CancelSearch();
        Model.CloseInspector();
        if(primary is {Member.Product:{} product,Members.Length:>0})
            await Model.Gallery.FocusAsync(product,primary.Members.Select(m=>m.AssetId).ToArray(),true,ct);
        else if(focus.ShowPack)await Model.NavigateAsync("pack",pack);
        else
        {
            await Model.Gallery.FocusAsync(asset.Name,[asset.AssetId],true,ct);
            desk.Select(asset.AssetId,false,false);
            await desk.ShowAsync(asset.AssetId);
            if(desk.Detail?.Item.AssetId!=asset.AssetId || desk.Detail.Item.Rev!=asset.Rev)
                throw new ReadFailure("stale_snapshot");
            Model.Inspecting=true;
        }
        nav.Check(focus.Session);
        ResetPosition();
        RestoreWindow();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
    }

    internal void EditorTileMenu(Control control,Tile tile)
    {
        if(editorList.Length==0)return;
        var item=new MenuItem {Header=Say("在 UE 内容浏览器中定位   Alt+B","Locate in UE Content Browser   Alt+B")};
        item.Click+=(_,_)=>Run(()=>LocateInEditorAsync(tile));
        control.ContextMenu=new ContextMenu {ItemsSource=new[]{item}};
        control.ContextMenu.Open(control);
    }

    internal async Task LocateInEditorAsync(Tile? clicked=null)
    {
        var nav=NavigationService;
        AssetReference[] items=clicked!=null && !Model.Desk.Selected.Contains(clicked.Asset.AssetId)?
            [new(Model.LibraryId,clicked.Asset.AssetId,clicked.Asset.Rev)]:await Model.SelectedReferencesAsync();
        if(items.Length is 0 or >24)throw new ReadFailure("invalid_input");
        var selected=Model.Desk.Filter.EditorSession;
        var matches=new List<EditorProject>();
        foreach(var peer in (await nav.ConnectedAsync(default)).Where(x=>selected==null || selected==x.Id))
        {
            var available=(await nav.ScopeAsync(peer.Id,null,default)).Members.Select(m=>m.Asset).ToHashSet();
            if(items.All(available.Contains))matches.Add(peer);
        }
        if(matches.Count!=1)
        {
            Model.Inform(Say("请选择同一已连接工程中的资产。如有多个会话，先从下方 UE 菜单选定。",
                "Select assets from one connected project. Pick the UE session below if several match."));
            return;
        }
        await nav.LocateAsync(matches[0].Id,items,null,_=>Task.CompletedTask,default);
        Model.Inform(Say($"已在 {matches[0].Name} 定位 {items.Length} 件资产。",$"Located {items.Length} in {matches[0].Name}."));
    }
}
