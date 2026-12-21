using System.Windows;
using System.Windows.Controls;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class SceneEditor
{
    string? observedScope;
    long visibilityPass;
    string? checkedList;
    async void RecheckAccess()
    {
        var scope=model.Desk?.ScopeEpoch;
        if(observedScope!=scope)
        {
            ++visibilityPass;
            observedScope=scope;
            checkedList=null;
            foreach(var row in rows)row.BindVerified(null);
        }
        // Reconnect can publish the new scope before the rescan publishes its readable list.
        // Never bind against a transitional page or substitute an available homonym.
        if(scope==null || !model.Local || !IsLoaded || model.Scanning || model.Page is not {} page ||
           page.ScopeEpoch!=scope || checkedList==page.ListId || rows.All(row=>row.Tile!=null))return;
        var pass=++visibilityPass;
        checkedList=page.ListId;
        try
        {
            foreach(var row in rows.Where(item=>item.Tile==null).ToArray())
            {
                var resolved=await model.ResolveAsync(row.Entry.AssetId);
                if(!IsLoaded || pass!=visibilityPass || model.Desk?.ScopeEpoch!=scope || page.ListId!=model.Page?.ListId)return;
                var saved=model.Desk.Scenes.FirstOrDefault(s=>s.SceneId==current.SceneId);
                var evidence=saved?.Entries.FirstOrDefault(e=>e.EntryId==row.Entry.EntryId && e.AssetId==row.Entry.AssetId);
                if(current.Revision!="0" && (saved?.Revision!=current.Revision || evidence==null))continue;
                row.BindVerified(resolved,evidence);
            }
            if(!busy)ShowState();
        }
        catch(Exception){Feedback.Text=TextOf("当前来源已改变。已保留备注和顺序，请核对不可用项。");}
    }
    static void ClearPhoto(Image view)
    {
        if(view.Tag is CancellationTokenSource pending){pending.Cancel();pending.Dispose();}
        view.Source=null;
        view.Tag=null;
    }
    void ItemHidden(object sender,RoutedEventArgs e)=>ClearPhoto((Image)sender);
    void ItemLoaded(object sender,RoutedEventArgs e)=>ShowPhoto((Image)sender);
    void ItemRebound(object sender,DependencyPropertyChangedEventArgs e)=>ShowPhoto((Image)sender);
    async void ShowPhoto(Image view)
    {
        ClearPhoto(view);
        if(!view.IsLoaded || view.DataContext is not Tile tile || model.Desk==null)return;
        var scope=model.Desk.ScopeEpoch;
        var request=new CancellationTokenSource();
        view.Tag=request;
        var picture=await cache.GetAsync(tile.Asset,120,request.Token);
        if(request==view.Tag && view.DataContext==tile && scope==model.Desk?.ScopeEpoch)view.Source=picture;
    }
}
