using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    void ConfigureStudio()
    {
        ClearText.Visibility=Visibility.Collapsed;
        MorePanel.AddHandler(ButtonBase.ClickEvent,new RoutedEventHandler((_,_)=>DismissMore()),true);
        PreviewMouseDown+=(_,e)=>
        {
            if(MorePanel.IsVisible && !MorePanel.IsMouseOver && !MoreButton.IsMouseOver)DismissMore();
            if(menuOpen && !Sidebar.IsMouseOver && !ToggleNavigation.IsMouseOver)CloseSidebar();
        };
    }
    void MoreTools(object sender,RoutedEventArgs e)
    {
        if(MorePanel.IsVisible){DismissMore();return;}
        CloseSidebar();
        MorePanel.Visibility=Visibility.Visible;
        MoreButton.Active=true;
        Second.Focus();
    }
    void DismissMore()
    {
        MorePanel.Visibility=Visibility.Collapsed;
        MoreButton.Active=false;
    }
    long draftRevision;
    void DraftChanged(object sender,TextChangedEventArgs e)
    {
        draftRevision++;
        if(ClearText!=null)ClearText.Visibility=Visible(Query.Text.Length>0);
        if(IsLoaded)ShowDraft();
    }
    void TopPicture(object sender,RoutedEventArgs e)
    {
        if(Model.SupportsPictures)PictureOptions(null);
        else SearchOptions(sender,e);
    }
    void ToggleMultiple(object sender,RoutedEventArgs e)
    {
        Multiple.Active=!Multiple.Active;
        if(Multiple.Active)
        {
            Model.CloseDetail();
            Model.Notify(TextOf("多选已开启。点击增减，Shift 连选，Ctrl+A 仅加选已载入的物件。"));
        }
        else Model.Notify(TextOf("单击物件查看详情。"));
        UpdateTools();
    }
    bool CurrentTile(Tile tile)=>Model.Online && Model.Page!=null && Model.LoadedTiles.Contains(tile);

    void QuickOptions(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        if(sender is not Button {DataContext:Tile t,Parent:StackPanel {Parent:Grid tile}} button ||
           !CurrentTile(t) || Child<Button>(tile) is not {} open || !PopulateMenu(open))return;
        var menu=open.ContextMenu!;
        menu.PlacementTarget=button;
        menu.Placement=PlacementMode.Bottom;
        menu.IsOpen=true;
    }
    async void QuickFavorite(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        if(sender is Button {DataContext:Tile t} && CurrentTile(t) && Model.Desk!=null && !Model.Saving)
            await RunAsync(()=>Model.FavoriteAsync(t.Asset.AssetId,!t.Starred));
    }
    async void QuickPick(object sender,RoutedEventArgs e)
    {
        e.Handled=true;
        if(sender is not Button {DataContext:Tile t} || !CurrentTile(t) || !t.CanPick || Model.Saving)return;
        string id=t.Asset.AssetId;
        await RunAsync(()=>t.InBasket?Model.RemoveAsync(id):Model.AddAsync([id]));
    }
}
