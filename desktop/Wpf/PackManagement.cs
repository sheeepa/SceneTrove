using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    static string CategoryTitle(string id)=>id switch
    {
        "environment"=>TextOf("场景环境"),"models"=>TextOf("模型包"),
        "materials"=>TextOf("材质包"),"textures"=>TextOf("贴图包"),
        "animation"=>TextOf("动画包"),"mixed"=>TextOf("混合资源"),_=>TextOf("跟随识别")
    };
    async Task PackSettingsAsync(string source,Pack? selected=null)
    {
        if(!Model.Local || Model.Scanning){Model.Notify(TextOf("请等当前操作核对完成。"));return;}
        var policy=await Model.ReadPackSettingsAsync(source);
        var list=await Model.ReadPacksAsync();
        if(!IsLoaded || policy.CatalogRev!=list.CatalogRev){Model.Notify(TextOf("包列表已变化，请重新打开。"));return;}
        var cards=list.Items.Where(p=>p.SourceId==source).ToArray();
        if(selected!=null && !cards.Any(x=>x.PackId==selected.PackId && x.Generation==selected.Generation))
        { Model.Notify(TextOf("包列表已变化，请重新打开。"));return; }
        var box=new StackPanel();
        var title=Model.LabelFor(source);
        var w=Sheet(TextOf("管理资产包"),730,695,box);
        var editing=new StackPanel();
        var checkPanel=new StackPanel{Visibility=Visibility.Collapsed};
        var status=Text(TextOf("此处调整图库和处理范围，原始文件保留在原位。"),13);
        status.Foreground=(Brush)FindResource("Accent");
        box.Children.Add(Text(TextOf("管理资产包")+"   /   "+title,20));
        box.Children.Add(status);
        box.Children.Add(editing);
        box.Children.Add(checkPanel);

        ComboBox Select(string label,string[] choices,int index=0)
        {
            var field=new ComboBox{ItemsSource=choices,SelectedIndex=choices.Length==0?-1:Math.Max(0,index),
                MaxDropDownHeight=280,ToolTip=label,Margin=new(4,3,4,6),Padding=new Thickness(9,6,9,6),
                Style=(Style)FindResource("SearchChoice")};
            AutomationProperties.SetName(field,label);
            return field;
        }
        WrapPanel Row(StackPanel owner)
        {
            var row=new WrapPanel{Margin=new(0,3,0,5)};
            owner.Children.Add(row);
            return row;
        }
        void Change(WrapPanel bar,string label,Func<PackChange> edit,bool enabled=true)
        {
            var btn=ActionButton(label,async (sender,_)=>{
                var button=(Button)sender;
                button.IsEnabled=false;
                try
                {
                    var change=edit();
                    var impact=await Model.PreviewPacksAsync(change);
                    if(!w.IsLoaded)return;
                    editing.Visibility=Visibility.Collapsed;
                    checkPanel.Children.Clear();
                    checkPanel.Visibility=Visibility.Visible;
                    status.Text=TextOf("确认前请核对范围");
                    checkPanel.Children.Add(Text(label,18));
                    if(change.Path.Length>0)checkPanel.Children.Add(Text(change.Path));
                    if(change.Value.Length>0)checkPanel.Children.Add(Text("→  "+(change.Action=="type"?CategoryTitle(change.Value):change.Value)));
                    checkPanel.Children.Add(Text(Phrase($"资产包 {impact.Before} → {impact.After}   ·   范围内 {impact.Affected} 个文件   ·   关联 {impact.Plans} 个方案")));
                    checkPanel.Children.Add(Text(change.Action switch
                    {
                        "exclude"=>TextOf("该目录将停止扫描并从图库移除。已保存的引用可能暂时不可用，恢复时需要重新核对。"),
                        "pause"=>TextOf("暂停此目录的后续处理，保留已核实的内容与范围。请手动继续。"),
                        "hide"=>TextOf("只在包首页收起，仍可在全部物件中查找。"),
                        "manual"=>TextOf("停止自动检查变化，现有记录保留。仍可手动重新扫描。"),
                        "merge"=>TextOf("合并后的封面以目标包为准。工程归属和已保存选择不变。"),
                        "automatic" or "single"=>TextOf("将重置该来源的手动分组、显示名称、类型和隐藏规则。保留暂停和排除的目录。"),
                        _=>TextOf("只更新拾景资料，不移动、重命名或删除原件。")
                    }));
                    var controls=Row(checkPanel);
                    var back=ActionButton(TextOf("取消"),(_,_)=>{
                        editing.Visibility=Visibility.Visible;checkPanel.Visibility=Visibility.Collapsed;status.Text="";
                    });
                    var commit=ActionButton(TextOf("确认更改"),async (o,_)=>{
                        controls.IsEnabled=false;
                        try
                        {
                            await Model.ApplyPacksAsync(change);
                            if(w.IsLoaded)w.Close();
                            if(IsLoaded)await StartPacksAsync();
                        }
                        catch(Exception e)
                        {
                            if(w.IsLoaded)
                            {
                                status.Text=e is CoreError c?c.Message:TextOf("请重新打开管理窗口核对当前状态。");
                                back.IsEnabled=true;controls.IsEnabled=true;((Button)o).IsEnabled=false;
                            }
                        }
                    });
                    commit.Name="CommitPackChange";
                    commit.Style=(Style)FindResource("Primary");
                    controls.Children.Add(back);controls.Children.Add(commit);
                    if(ShowActivated)back.Focus();
                }
                catch(Exception e){status.Text=e is CoreError c?c.Message:TextOf("无法预览，请重新核对目录和输入。");}
                finally{button.IsEnabled=true;}
            });
            btn.IsEnabled=enabled;
            bar.Children.Add(btn);
        }
        var general=Row(editing);
        Change(general,policy.Watch?TextOf("关闭自动检查"):TextOf("开启自动检查"),()=>Workspace.PackEdit(policy,policy.Watch?"manual":"watch"));
        Change(general,TextOf("重新自动分包"),()=>Workspace.PackEdit(policy,"automatic"));
        Change(general,TextOf("合为一个包"),()=>Workspace.PackEdit(policy,"single"));
        Change(general,TextOf("撤销上次调整"),()=>Workspace.PackEdit(policy,"undo"),policy.CanUndo);
        general.Children.Add(ActionButton(TextOf("改为只链接子目录…"),async (_,_)=>{
            var dialog=new Microsoft.Win32.OpenFolderDialog{Title=TextOf("选择需要单独链接的子目录"),AddToRecent=false};
            if(dialog.ShowDialog(w)==true)
            {
                w.Close();await RunAsync(()=>InspectSourceAsync(dialog.FolderName));
            }
        }));
        var lines=new StackPanel();
        if(cards.Length>0)
        {
            var picker=Select(TextOf("资产包"),cards.Select(c=>c.Name+"    ·    "+c.Path).ToArray(),
                Array.FindIndex(cards,c=>c.PackId==selected?.PackId));
            editing.Children.Add(picker);
            void ShowSelection()
            {
                if(picker.SelectedIndex<0)return;
                var item=cards[picker.SelectedIndex];
                lines.Children.Clear();
                lines.Children.Add(Text(Boundary(item)+"   ·   "+PackType(item)+"   ·   "+Phrase($"本包共 {item.Total} 个文件")));
                var personal=Row(lines);
                var label=new TextBox{Text=item.Name,MaxLength=80,Width=226,Margin=new(4,2,6,2)};
                AutomationProperties.SetName(label,TextOf("包显示名"));
                personal.Children.Add(label);
                Change(personal,TextOf("改显示名"),()=>Workspace.PackEdit(policy,"rename",item.Path,label.Text.Trim()));
                string[] kinds=["","models","materials","textures","environment","animation","mixed"];
                var kind=Select(TextOf("主要类型"),kinds.Select(CategoryTitle).ToArray(),Array.IndexOf(kinds,item.Category));
                kind.Width=145;personal.Children.Add(kind);
                Change(personal,TextOf("更正类型"),()=>Workspace.PackEdit(policy,"type",item.Path,kinds[kind.SelectedIndex]));
                var actions=Row(lines);
                Change(actions,item.Paused?TextOf("继续处理"):TextOf("暂停此包"),
                    ()=>Workspace.PackEdit(policy,item.Paused?"resume":"pause",item.Path));
                Change(actions,item.Hidden?TextOf("显示此包"):TextOf("收起此包"),
                    ()=>Workspace.PackEdit(policy,item.Hidden?"show":"hide",item.Path));
                var peers=cards.Where(p=>p.PackId!=item.PackId).ToArray();
                if(peers.Length>0)
                {
                    var peer=Select(TextOf("合并目标"),peers.Select(p=>p.Name+"   ·   "+p.Path).ToArray());
                    peer.Width=230;
                    actions.Children.Add(peer);
                    Change(actions,TextOf("合入所选包"),()=>Workspace.PackEdit(policy,"merge",item.Path,peers[peer.SelectedIndex].Path));
                }
            }
            picker.SelectionChanged+=(_,_)=>ShowSelection();
            ShowSelection();
        }
        editing.Children.Add(lines);
        var directories=policy.Folders.Where(f=>f.Length>0).ToArray();
        if(directories.Length>0)
        {
            editing.Children.Add(Text(TextOf("目录边界"),16));
            editing.Children.Add(Text(TextOf("拆出子目录可保留其他分组。指定展示根会把该目录下的内容归组，原工程结构不变。"),13));
            var dir=Select(TextOf("子目录"),directories,Array.IndexOf(directories,selected?.Path));
            editing.Children.Add(dir);
            var row=Row(editing);
            Change(row,TextOf("拆为独立包"),()=>Workspace.PackEdit(policy,"split",directories[dir.SelectedIndex]));
            Change(row,TextOf("指定为展示根"),()=>Workspace.PackEdit(policy,"root",directories[dir.SelectedIndex]));
            Change(row,TextOf("排除此目录"),()=>Workspace.PackEdit(policy,"exclude",directories[dir.SelectedIndex]));
        }
        foreach(var rule in policy.Rules.Where(x=>x.Action is "exclude" or "pause"))
        {
            var row=Row(editing);
            Change(row,rule.Action=="exclude"?TextOf("恢复目录"):TextOf("继续处理"),
                ()=>Workspace.PackEdit(policy,rule.Action=="exclude"?"restore":"resume",rule.Path));
            row.Children.Add(Text(rule.Path.Length>0?rule.Path:title));
        }
        if(policy.Missing.Length>0)
        {
            editing.Children.Add(Text(TextOf("上次未找到，请核对目录或重新扫描"),15));
            editing.Children.Add(Text(string.Join("\n",policy.Missing),13));
        }
    }
}
