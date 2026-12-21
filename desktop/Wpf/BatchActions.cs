using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    void SelectionControls(Desk? desk,bool active,bool basket)
    {
        var count=Model.Selected.Count;
        var locked=desk is {Unavailable:>0};
        var inside=desk?.Basket.Count(id=>Model.Selected.Contains(id))??0;
        var starred=desk?.Favorites.Count(id=>Model.Selected.Contains(id))??0;
        RemoveSelected.Visibility=Visible(basket && inside>0);
        RemoveSelected.Content=Phrase($"移出 {inside} 件");
        RemoveSelected.IsEnabled=active && !locked;
        BatchStar.Visibility=BatchNotes.Visibility=Visible(count>1);
        BatchStar.Content=count==starred?Phrase($"取消收藏 {count} 件"):Phrase($"收藏 {count-starred} 件");
        BatchNotes.IsEnabled=BatchStar.IsEnabled=active;
        if(!AddSelected.IsEnabled && basket)AddSelected.Visibility=Visibility.Collapsed;
        if(locked)
        {
            AddSelected.IsEnabled=ClearBasket.IsEnabled=InBasket.IsEnabled=false;
            ClearBasket.ToolTip=Model.UnavailableText;
            if(basket)
            {
                BlockedBasket.Visibility=Visibility.Visible;
                BlockedBasketText.Text=Model.UnavailableText;
                if(Model.Page?.Total==0)EmptyReason.Text=Model.UnavailableText;
            }
        }
        else ClearBasket.ToolTip=null;
        if(!locked || !basket)BlockedBasket.Visibility=Visibility.Collapsed;
    }
    async void BatchFavorite(object sender,RoutedEventArgs e)
    {
        if(Model.Desk is not {} desk || Model.Selected.Count==0)return;
        var items=Model.Selected.ToArray();
        bool add=items.Except(desk.Favorites).Any();
        await RunAsync(()=>Model.ChangeMembersAsync(true,add,items,desk));
    }
    void RemoveSelection(object sender,RoutedEventArgs e)=>AskRemove(false);
    void AskRemove(bool clear)
    {
        if(Model.Desk is not {} desk || Model.Saving || Model.PendingOperation!=null)return;
        if(desk.Unavailable>0){Model.Notify(Model.UnavailableText);return;}
        var targets=clear?desk.Basket:desk.Basket.Where(Model.Selected.Contains).ToArray();
        if(targets.Length==0)return;
        var pane=new StackPanel();
        string header=clear?Phrase($"清空选材篮中的 {targets.Length} 件？"):Phrase($"从选材篮移出所选的 {targets.Length} 件？");
        pane.Children.Add(Text(header,19));
        pane.Children.Add(Text(Phrase($"当前篮中 {desk.Basket.Length} 件，确认后剩余 {desk.Basket.Length-targets.Length} 件。")));
        pane.Children.Add(Text(TextOf("保留原件、收藏和已保存方案。可在本窗口撤销，按原顺序恢复。")));
        var window=Sheet(TextOf("核对选材范围"),510,312,pane);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=ActionButton(TextOf("取消"),(_,_)=>window.Close());
        cancel.Name="CancelRemoval";
        actions.Children.Add(cancel);
        var ok=ActionButton(clear?TextOf("确认清空篮子"):TextOf("确认移出"),async (s,_)=>{
            if(!window.IsVisible)return;
            ((Button)s).IsEnabled=false;
            window.Close();
            await RunAsync(()=>Model.ChangeMembersAsync(false,false,targets,desk));
        });
        ok.Foreground=(Brush)FindResource("Warning");
        ok.Name="ConfirmRemoval";
        actions.Children.Add(ok);
        pane.Children.Add(actions);
        cancel.Focus();
    }
    async void EditSelection(object sender,RoutedEventArgs e)
    {
        var selected=Model.Selected.ToArray();
        if(selected.Length>0)await RunAsync(()=>EditNotesAsync(selected));
    }
    async Task EditNotesAsync(string[] keys)
    {
        var prepared=await Model.PrepareNotesAsync(keys);
        if(!IsLoaded || !Model.Online)return;
        bool bulk=prepared.Rows.Length>1;
        var pane=new StackPanel();
        var first=prepared.Rows[0];
        pane.Children.Add(Text(bulk?Phrase($"批量更正 {keys.Length} 件"):first.Asset.Name,18));
        pane.Children.Add(Text(TextOf("只改本机说明与组成。保留原名、原件和工程类型，人工说明优先于识图推断。"),13));
        var roles=new[]{"unknown","whole","part","group"};
        var names=new List<string>{TextOf("完整性待核对"),TextOf("整件"),TextOf("部件"),TextOf("成组")};
        if(bulk)names.Add(TextOf("保留各自的组成"));
        var picker=new ComboBox{Style=(Style)FindResource("SearchChoice"),Padding=new Thickness(8,6,8,6),
            ItemsSource=names,Margin=new Thickness(4,8,4,8),SelectedIndex=bulk?4:Math.Max(0,Array.IndexOf(roles,first.Asset.Form)),MinHeight=31};
        AutomationProperties.SetName(picker,TextOf("组成"));
        bool classify=Model.Local && prepared.Rows.All(row=>new Tile(row.Asset).Selectable);
        if(classify)pane.Children.Add(picker);
        var keep=new CheckBox{IsChecked=bulk,Content=TextOf("保留各自的更正说明")};
        if(bulk)pane.Children.Add(keep);
        var note=new TextBox{Text=bulk?"":first.Note??"",MaxLength=128,TextWrapping=TextWrapping.Wrap,MinHeight=36};
        AutomationProperties.SetName(note,TextOf("更正说明"));
        pane.Children.Add(Text(TextOf("更正说明"),13));
        pane.Children.Add(note);
        var diff=new StackPanel();
        pane.Children.Add(new ScrollViewer{MaxHeight=bulk?220:136,Content=diff,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var message=Text("",13);
        pane.Children.Add(message);
        var actions=new WrapPanel();
        var window=Sheet(TextOf("拾景 · 更正标注"),568,bulk?622:468,pane);
        string? Role()=>classify && picker.SelectedIndex is >=0 and <4?roles[picker.SelectedIndex]:null;
        string? Value()=>note.Text.Trim().Length==0?null:note.Text.Trim();
        var ok=ActionButton(TextOf("保存更正"),async (s,_)=>{
            if(!window.IsVisible)return;
            ((Button)s).IsEnabled=false;
            try
            {
                await Model.ChangeNotesAsync(prepared,Value(),Role(),keep.IsChecked==true);
                if(window.IsVisible)window.Close();
            }
            catch(CoreError error){message.Text=error.Message;message.Foreground=(Brush)FindResource("Warning");}
            finally {if(window.IsVisible)((Button)s).IsEnabled=Model.PendingOperation==null;}
        });
        ok.Style=(Style)FindResource("Primary");
        actions.Children.Add(ok);
        actions.Children.Add(ActionButton(TextOf("恢复原始标注"),(_,_)=>{
            keep.IsChecked=false;
            if(classify)picker.SelectedIndex=0;
            note.Clear();
        }));
        actions.Children.Add(ActionButton(TextOf("取消"),(_,_)=>window.Close()));
        pane.Children.Add(actions);
        var previews=prepared.Rows.Select(row=>{
            var line=Text("",13);diff.Children.Add(line);
            return (row,line);
        }).ToArray();
        void Describe()
        {
            int changes=0;
            note.IsEnabled=keep.IsChecked!=true;
            foreach(var (row,line) in previews)
            {
                var after=keep.IsChecked==true?row.Note:Value();
                var role=Role()==null?row.Type:names[picker.SelectedIndex];
                bool changed=after!=row.Note || role!=row.Type;
                if(changed)changes++;
                line.Foreground=(Brush)FindResource(changed?"Ink":"Subtle");
                string summary=row.Type+" · "+(row.Note??"—")+"   →   "+role+" · "+(after??"—");
                line.Text=row.Asset.Name+"  ·  "+row.Source+"\n"+summary;
            }
            message.Text=Phrase($"已核对 {keys.Length} 件，将更正 {changes} 件。");
            ok.IsEnabled=changes>0 && !Model.Saving && Model.PendingOperation==null;
        }
        picker.SelectionChanged+=(_,_)=>Describe();
        note.TextChanged+=(_,_)=>Describe();
        keep.Checked+=(_,_)=>Describe();
        keep.Unchecked+=(_,_)=>Describe();
        Describe();
    }
}
