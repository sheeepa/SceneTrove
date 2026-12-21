using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    bool menuOpen;
    bool Compact=>ActualWidth<(IsEnglish?1050:930);
    void ToggleSidebar(object sender,RoutedEventArgs e)
    {
        menuOpen=!menuOpen;
        Fit();
        if(menuOpen)AllButton.Focus();
        else Query.Focus();
    }
    void CloseSidebar()
    {
        if(!menuOpen)return;
        menuOpen=false;
        Fit();
    }
    void Fit()
    {
        if(!IsInitialized || ActualWidth<=0)return;
        bool small=Compact;
        bool canPin=ActualWidth>=(IsEnglish?1190:1130);
        bool drawer=(!canPin || !pinned) && !Model.Demo;
        if(!small)menuOpen=false;
        bool low=ActualHeight<500;
        bool tiny=ActualWidth<745;
        var side=IsEnglish?244:226;
        bool details=Model.Demo || Model.Detail!=null || Model.Inspecting!=null;
        LeftColumn.Width=new GridLength(small?0:side);
        RightColumn.Width=new GridLength(!details || drawer?0:IsEnglish?350:326);
        Brand.Width=side;
        Brand.Visibility=Visible(!small);
        ToggleNavigation.Visibility=DismissSidebar.Visibility=Visible(small);
        LanguageButton.Visibility=Visible(!small);
        NavLanguage.Visibility=Visible(small);
        ZoomTitle.Visibility=Visible(!small && ActualWidth>1200);
        MenuLanguage.Visibility=Visible(small);
        Grid.SetColumn(Sidebar,small?1:0);
        Sidebar.Visibility=Visible(!small || menuOpen);
        Sidebar.HorizontalAlignment=small?HorizontalAlignment.Left:HorizontalAlignment.Stretch;
        Sidebar.Width=small?244:double.NaN;
        Grid.SetColumn(DetailPanel,drawer?1:2);
        DetailPanel.HorizontalAlignment=drawer?HorizontalAlignment.Right:HorizontalAlignment.Stretch;
        DetailPanel.Width=drawer?Math.Min(352,ActualWidth*.58):double.NaN;
        DetailPanel.Visibility=Visible(details);
        Toolbar.Height=low?46:small?51:60;
        ListHeader.Margin=new Thickness(8,low?1:small?5:10,10,low?1:small?6:10);
        Footer.Height=low?24:30;
        Zoom.Width=small?70:92;
        AddSource.IconOnly=BasketButton.IconOnly=small;
        Multiple.IconOnly=FilterButton.IconOnly=tiny;
        GoBack.Visibility=GoNext.Visibility=Visible(!tiny);
        Zoom.Visibility=Visible(!tiny);
        AppliedScroll.MaxHeight=low?38:small?68:92;
        PinInspector.Visibility=Visible(canPin && !Model.Demo);
        PinInspector.Content=pinned?TextOf("浮动"):TextOf("固定");
        PinInspector.ToolTip=pinned?TextOf("切换到浮动抽屉"):TextOf("将详情固定在右侧");
        DrawerShade.Visibility=Visible(details && drawer);
        PhotoWell.Height=low?103:Math.Clamp((ActualHeight-405)*.69,130,246);
        KeyboardNavigation.SetTabNavigation(DetailPanel,drawer?KeyboardNavigationMode.Cycle:KeyboardNavigationMode.Continue);
    }

    void CardMenu(object sender,ContextMenuEventArgs e)
    {
        if(sender is not Button card || !PopulateMenu(card))e.Handled=true;
    }
    public bool PopulateMenu(Button button)
    {
        if(button is not {DataContext:Tile t, ContextMenu:{} menu} || !Model.Online)return false;
        var original=t.Asset;
        var scope=Model.Page?.ScopeEpoch;
        menu.Items.Clear();
        void Add(string title, Func<Task> run)
        {
            var command=new MenuItem{Header=title};
            command.Click+=async (_,_)=>{
                if(button.DataContext!=t || !Model.Online || Model.Page?.ScopeEpoch!=scope)return;
                await RunAsync(run);
            };
            menu.Items.Add(command);
        }
        var id=original.AssetId;
        Add(TextOf("查看详情"),async ()=>{Model.Select(id,false,false);await Model.ShowAsync(id);});
        Add(Model.Selected.Contains(id)?TextOf("取消选择此项"):TextOf("加选此项"),()=>{
            Model.Select(id,true,false);return Task.CompletedTask;
        });
        if(Model.Desk is {} desk)
        {
            var inBasket=desk.Basket.Contains(id);
            if(t.Selectable || !Model.Local)
                Add(inBasket?TextOf("移出选材篮"):TextOf("加入选材篮"),()=>inBasket?Model.RemoveAsync(id):Model.AddAsync([id]));
            var favorite=desk.Favorites.Contains(id);
            Add(favorite?TextOf("取消收藏"):TextOf("收藏"),()=>Model.FavoriteAsync(id,!favorite));
        }
        if(Model.Local)
        {
            Add(TextOf("从当前结果排除"),async ()=>{
                if(Model.Filter.ExcludeIds is {Length:>=512}){
                    Model.Notify(TextOf("已达到 512 件排除上限，请在筛选中核对。"));
                    return;
                }
                if(Query.Text.Trim()!=Model.Filter.Name){
                    Model.Notify(TextOf("搜索框有新输入，请先完成查找再排除。"));
                    return;
                }
                RememberNames([id]);
                var omit=(Model.Filter.ExcludeIds??[]).Append(id).Distinct().ToArray();
                await Model.ChangeConditionsAsync(Model.Filter with {ExcludeIds=omit});
                if(Model.Page!=null && Model.Filter.ExcludeIds?.Contains(id)==true)
                    Model.Notify(Phrase($"当前已排除 {omit.Length} 件，可在筛选中恢复。选材篮和已存方案保持原样。"));
            });
            Add(TextOf("在工程目录查看"),async ()=>{
                var slash=original.ObjectKey.LastIndexOf('/');
                string? parent=slash<0?null:original.ObjectKey[..(slash+1)];
                Query.Clear();
                await Model.SearchAsync(new("",[original.SourceId],Folder:parent,Pack:Model.Filter.Pack),project:true);
                await Model.LoadTreeAsync();
                await Model.LocateAsync(id);
                Restore();
            });
        }
        Add(TextOf("复制相对路径"),()=>{
            try{Clipboard.SetText(original.ObjectKey);Model.Notify(TextOf("已复制相对路径。"));}
            catch(System.Runtime.InteropServices.COMException){Model.Notify(TextOf("剪贴板暂不可用。"));}
            return Task.CompletedTask;
        });
        return true;
    }
    public bool Composing=>composing;
    void CompositionChanged(bool active)=>composing=active;
    internal static bool IsShortcut(KeyEventArgs e)=>e.Key is not (Key.ImeProcessed or Key.DeadCharProcessed);
}
