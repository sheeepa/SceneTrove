using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed partial class ExchangeSearchWindow
{
    readonly Button basketButton=Action("CrossBasket",Say("选材篮与集合","Basket & collections"));

    async Task UseBasketAsync(LibraryHit? addItem=null)
    {
        if(closed || selecting || IsSearching || service is not ISharedBasket basket) return;
        selecting=true;
        RefreshControls();
        var ct=lifetime.Token;
        try
        {
            string[] approved=libraries.Where(row=>row.Selected).Select(row=>row.Grant.Id).ToArray();
            var view=await basket.BasketAsync(approved,ct);
            ct.ThrowIfCancellationRequested();
            BasketCommand? change;
            if(addItem!=null)
            {
                bool exists=view.Items.Any(r=>r.Asset==addItem.Asset);
                if (exists) { Warn(Say("这份修订已在选材篮中。","That revision is already in your basket.")); return; }
                change=new(view.Snapshot,"add",[addItem.Asset]);
            }
            else change=await ChooseAsync(view);
            if(change==null) return;
            ct.ThrowIfCancellationRequested();
            var updated=await basket.ApplyBasketAsync(approved,change,Guid.NewGuid().ToString("N"),ct);
            if(closed) return;
            Warn(null);
            status.Text=updated.Action switch
            {
                "add"=>Say($"已入篮 {updated.Changed} 件",$"Added {updated.Changed} to the basket"),
                "save"=>Say($"已把集合「{change.Title}」保存到当前库",$"Saved “{change.Title}” in the current library"),
                _=>Say($"已移出 {updated.Changed} 件，原件保持不变",$"Removed {updated.Changed} entries. Files are unchanged.")
            };
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested) { }
        catch(Exception e) when(e is ReadFailure or IOException or UnauthorizedAccessException)
        {
            if(!closed) { ClearRows(); Warn(Problem(e is ReadFailure f?f.Code:"invalid_path")); }
        }
        finally { selecting=false; if(!closed) RefreshControls(); }
    }

    async Task<BasketCommand?> ChooseAsync(BasketView view)
    {
        var text=Say("选材篮与集合","Basket & collections");
        var panel=Dialogs.Stack(Dialogs.Text(Say("显示当前库及已勾选的外库。只保存指定修订的引用。关闭窗口不会清空选材篮。",
            "Showing this library and checked libraries. Only pinned references are saved. Closing this window keeps your basket."),true));
        foreach(var label in view.Disconnected)
            panel.Children.Add(Dialogs.Text(Say("资料库未连接   ","Library disconnected   ")+label,true));
        var labelText=Line(Say($"本次可见   {view.Items.Length} 件",$"Visible in this scope   {view.Items.Length}"),15,Amber);
        labelText.FontWeight=FontWeight.SemiBold;
        panel.Children.Add(labelText);
        string Origin(BasketEntry item)=>item.Asset.LibraryId==view.Owner?Say("当前库","Current library"):item.Library;
        string Name(BasketEntry item)=>item.Name+"   ·   "+item.Format+"   ·   "+Origin(item)+" / "+item.Pack+
            Say("   ·   修订 ","   ·   rev ")+item.Asset.Revision+(item.Offline?Say("   ·   离线","   ·   offline"):"");
        var choices=view.Items.Select(item=>
        {
            var box=new CheckBox {Content=Dialogs.Text(Name(item))};
            ToolTip.SetTip(box,Name(item)+"\n"+ShortId(item.Asset.LibraryId)+" / "+ShortId(item.Asset.AssetId));
            return (Item:item,Box:box);
        }).ToArray();
        var feedback=Dialogs.Text("");
        feedback.Foreground=Warning;
        var action=new ComboBox { Name="BasketAction",SelectedIndex=0,ItemsSource=new[]{
            Say("保存所选为普通集合","Save selected as collection"),Say("移出所选","Remove selected"),
            Say("清空本次可见成员","Clear visible entries")} };
        var title=new TextBox { Name="CollectionTitle",MaxLength=128,PlaceholderText=Say("集合名称","Collection name") };
        if(choices.Length!=0)
        {
            void Set(bool check) { foreach(var p in choices) p.Box.IsChecked=check; }
            var select=Dialogs.Button(Say("选择本次可见项","Select visible"),()=>Set(true));
            select.Name="BasketSelectAll";
            panel.Children.Add(Dialogs.Line(select,Dialogs.Button(Say("取消选择","Deselect"),()=>Set(false))));
            var items=new StackPanel {Spacing=2};
            foreach(var pair in choices) items.Children.Add(pair.Box);
            panel.Children.Add(new ScrollViewer {Content=items,MaxHeight=228});
            panel.Children.Add(action);
            panel.Children.Add(title);
            panel.Children.Add(Dialogs.Text(Say("集合归属当前库   ","Collection owner   ")+ShortId(view.Owner),true));
            action.SelectionChanged+=(_,_)=>title.IsVisible=action.SelectedIndex==0;
            panel.Children.Add(feedback);
        }
        if(view.Collections.Length>0)
        {
            panel.Children.Add(Line(Say("当前库的普通集合","Collections in this library"),15,Amber));
            foreach(var collection in view.Collections)
            {
                var entries=new StackPanel{Spacing=6};
                foreach(var m in collection.Members) entries.Children.Add(Dialogs.Text(Name(m),true));
                panel.Children.Add(new Expander {Header=collection.Title,Content=entries,
                    HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch});
            }
        }
        bool Valid()
        {
            int count=choices.Count(x=>x.Box.IsChecked==true);
            if (action.SelectedIndex==2) count=choices.Length;
            if (count is <1 or >512)
            {
                feedback.Text=Say("请选择 1 到 512 件物件。","Choose 1 to 512 assets.");
                return false;
            }
            if (action.SelectedIndex==0 && string.IsNullOrWhiteSpace(title.Text))
            {
                feedback.Text=Say("请填写集合名称。","Enter a collection name.");
                return false;
            }
            return action.SelectedIndex>=0;
        }
        if(!await Dialogs.ShowAsync(this,text,panel,choices.Length==0?null:Say("继续","Continue"),720,645,Valid)) return null;
        var chosen=choices.Where(p=>action.SelectedIndex==2 || p.Box.IsChecked==true).Select(p=>p.Item.Asset).ToArray();
        if(action.SelectedIndex==0) return new(view.Snapshot,"save",chosen,title.Text!.Trim());
        if(!await Dialogs.AskAsync(this,text,Say($"将从选材篮移出这次核对的 {chosen.Length} 件。原件、收藏和已保存集合会保留。",
            $"Remove the {chosen.Length} reviewed entries from the basket? Keep files, favorites and saved collections."),
            Say("确认移出","Remove"))) return null;
        return new(view.Snapshot,action.SelectedIndex==1?"remove":"clear",chosen);
    }
}
