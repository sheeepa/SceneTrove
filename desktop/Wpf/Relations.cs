using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    async void RelationsClick(object sender,RoutedEventArgs e)=>await RunAsync(ShowRelationshipsAsync);
    public async Task ShowRelationshipsAsync()
    {
        if(!Model.CanLinkItems || Model.Detail?.Item is not {} focus)return;
        var current=await Model.RelationsAsync(focus);
        var peers=Model.LoadedTiles.Select(t=>t.Asset).ToList();
        foreach(var key in (Model.Desk?.Basket??[]).Take(32))
        {
            if(peers.Any(v=>v.AssetId==key))continue;
            var tile=await Model.ResolveAsync(key);
            if(tile!=null)peers.Add(tile.Asset);
        }
        if(!Model.InCurrentCatalog(current.Stamp) || !IsLoaded || Model.Detail?.Item.AssetId!=focus.AssetId)return;
        var host=new StackPanel();
        var dialog=Sheet(TextOf("关联与版本"),810,725,host);
        var token=new CancellationTokenSource();
        var path=new Stack<Asset>();
        var hint=Text("",13);
        var content=new StackPanel();
        bool busy=false;
        void Guard(object? _,PropertyChangedEventArgs args)
        {
            if(!Model.InCurrentCatalog(current.Stamp) && dialog.IsLoaded)dialog.Close();
        }
        Model.PropertyChanged+=Guard;
        dialog.Closed+=(_,_)=>{token.Cancel();Model.PropertyChanged-=Guard;token.Dispose();};
        string Label(Asset asset)=>new Tile(asset).Type+"   ·   "+Model.LabelFor(asset.SourceId)+"  /  "+asset.ObjectKey;
        async Task Run(Func<Task> operation)
        {
            if(busy || !dialog.IsLoaded)return;
            busy=true;
            content.IsEnabled=false;
            hint.Text=TextOf("正在核对本机记录…");
            try{await operation();hint.Text=TextOf("只更新图库记录，不移动、删除或替换文件。");}
            catch(OperationCanceledException){}
            catch(CoreError error){hint.Text=error.Code=="Blocked"?TextOf("请先将对方从已有分组中拆出，再重新核对。"):error.Message;}
            catch(Exception){hint.Text=TextOf("请重新打开并核对来源。");}
            finally{content.IsEnabled=true;busy=false;}
        }
        Button ActionButton(string text,Func<Task> act,string name="")
        {
            var b=new Button{Content=text,Name=name,FontSize=13,Padding=new Thickness(10,6,10,6),Margin=new Thickness(3,4,3,4)};
            b.Click+=async(_,_)=>await Run(act);return b;
        }
        async Task Change(PeerKey peer,string action)
        {
            current=await Model.DecideRelationAsync(current,peer,action);
            if(dialog.IsLoaded)Render();
        }
        async Task Move(Asset target,bool back=false)
        {
            var next=await Model.RelationsAsync(target);
            if(!dialog.IsLoaded)return;
            if(back)path.Pop();else path.Push(current.Root);
            current=next;Render();
        }
        TextBlock Subtle(string text)
        {
            var t=Text(text,12);t.Foreground=(Brush)FindResource("Subtle");return t;
        }
        void Render()
        {
            host.Children.Clear();
            content.Children.Clear();
            var root=current.Root;
            host.Children.Add(Text(root.Name,20));
            host.Children.Add(Subtle(Label(root)));
            hint.Foreground=(Brush)FindResource("Accent");
            hint.Text=TextOf("只更新图库记录，不移动、删除或替换文件。");
            host.Children.Add(hint);
            host.Children.Add(content);
            var controls=new WrapPanel();
            content.Children.Add(controls);
            if(path.TryPeek(out var prior))controls.Children.Add(ActionButton(TextOf("返回上一件"),()=>Move(prior,true)));
            if(current.Undo is {} undo)controls.Children.Add(ActionButton(TextOf("撤销上次关联操作"),()=>Change(undo,"undo"),"UndoLink"));
            var duplicates=new StackPanel();
            async Task Suggestions()
            {
                var result=await Model.DuplicatesAsync(current,token.Token);
                if(!dialog.IsLoaded)return;
                duplicates.Children.Clear();
                duplicates.Children.Add(Text(TextOf("已比较")+"  "+result.Scanned+"   ·   "+TextOf("内容相同的副本")+"  "+result.Duplicates+
                    "   ·   "+TextOf("副本主文件合计")+"  "+Workspace.SizeText(result.CopyBytes)));
                duplicates.Children.Add(Subtle(TextOf("每次核对最多 48 个候选。相似度只作提示，主件相同也要核对外链。")+
                    (result.Limited || result.Skipped!=0?"  "+TextOf("本次仅核对部分文件。"):"")));
                foreach(var match in result.Items)
                {
                    var peer=new PeerKey(match.Item.AssetId,match.Item.Rev);
                    var title=Workspace.SimilarityName(match.Kind)+"   ·   "+Workspace.SizeText(match.Bytes);
                    if(match.Declined)title+="   ·   "+TextOf("已忽略");
                    if(match.Grouped)title+="   ·   "+TextOf("已关联");
                    duplicates.Children.Add(Text(title));
                    duplicates.Children.Add(Subtle(Label(match.Item)));
                    if(match.Kind=="identical" && !match.SameDependencies)
                        duplicates.Children.Add(Subtle(TextOf("外部依赖不同或未核实")));
                    var actions=new WrapPanel();
                    if(path.Count<6)actions.Children.Add(ActionButton(TextOf("查看关联"),()=>Move(match.Item)));
                    actions.Children.Add(ActionButton(TextOf("对比"),()=>CompareAsync([root.AssetId,match.Item.AssetId])));
                    if(!match.Grouped)
                    {
                        if(!match.Declined)actions.Children.Add(ActionButton(TextOf("确认为同物件"),()=>Change(peer,"same"),"AcceptSuggestion"));
                        actions.Children.Add(ActionButton(match.Declined?TextOf("重新考虑"):TextOf("忽略此建议"),
                            ()=>Change(peer,match.Declined?"reconsider":"decline")));
                    }
                    duplicates.Children.Add(actions);
                }
                if(result.Items.Length==0)duplicates.Children.Add(Text(TextOf("当前比较范围内没有建议。")));
            }
            controls.Children.Add(ActionButton(TextOf("检查重复与相近项"),Suggestions,"FindDuplicates"));
            content.Children.Add(duplicates);
            if(current.Aliases>0)content.Children.Add(Subtle(TextOf("此来源中已隔离的多链接文件（按文件身份计）")+"   "+current.Aliases));
            content.Children.Add(Text(TextOf("同一物件的其他表示"),16));
            var members=current.Items.Where(t=>t.Kind=="member" && t.Item!=null).ToArray();
            foreach(var link in members)
            {
                var asset=link.Item!;
                var peer=new PeerKey(asset.AssetId,asset.Rev);
                content.Children.Add(Subtle((link.Preferred?TextOf("优先版本")+"   ·   ":"")+Workspace.LinkRole(link.Role)+"   ·   "+Label(asset)));
                var actions=new WrapPanel();
                if(path.Count<6)actions.Children.Add(ActionButton(TextOf("查看关联"),()=>Move(asset)));
                actions.Children.Add(ActionButton(TextOf("对比"),()=>CompareAsync([root.AssetId,asset.AssetId])));
                if(!link.Preferred)actions.Children.Add(ActionButton(TextOf("设为优先版本"),()=>Change(peer,"prefer")));
                actions.Children.Add(ActionButton(TextOf("拆出此件"),()=>Change(peer,"separate"),"SeparateItem"));
                content.Children.Add(actions);
            }
            if(members.Length>0 && members.Any(t=>t.Preferred))
                content.Children.Add(ActionButton(TextOf("设当前件为优先版本"),()=>Change(new(root.AssetId,root.Rev),"prefer")));
            var available=peers.Append(focus).Where(t=>t.AssetId!=root.AssetId && members.All(m=>m.Item?.AssetId!=t.AssetId))
                .DistinctBy(a=>a.AssetId).Take(80).ToArray();
            if(available.Length>0)
            {
                content.Children.Add(Subtle(TextOf("从已加载的图库或选材篮选择另一件。关联不会改动已保存的方案。")));
                var target=new ComboBox{Name="LinkTarget",ItemsSource=available.Select(Label).ToArray(),MaxDropDownHeight=250,
                    Margin=new Thickness(4),MinHeight=33,Style=(Style)FindResource("SearchChoice")};
                System.Windows.Automation.AutomationProperties.SetName(target,TextOf("关联目标"));
                content.Children.Add(target);
                var actions=new WrapPanel{IsEnabled=false};
                target.SelectionChanged+=(_,_)=>actions.IsEnabled=target.SelectedIndex>=0;
                foreach(var key in new[]{"same","version","derived"})
                    actions.Children.Add(ActionButton(Workspace.LinkRole(key),()=>{
                        var asset=available[target.SelectedIndex];return Change(new(asset.AssetId,asset.Rev),key);
                    },"Link"+key));
                content.Children.Add(actions);
            }
            content.Children.Add(Text(TextOf("来源文件与直接引用"),16));
            var refs=current.Items.Where(t=>t.Kind!="member").ToList();
            if(refs.Count==0)content.Children.Add(Subtle(TextOf("尚无已核实的直接引用。")));
            foreach(var link in refs)
            {
                string direction=link.Kind switch
                {
                    "consumer"=>TextOf("引用此件"),"missing"=>TextOf("缺失"),"unresolved"=>TextOf("未能核对"),_=>TextOf("依赖")
                };
                var detail=direction+"   ·   "+Workspace.LinkRole(link.Role)+"   ·   ";
                if(link.Item is {} other && path.Count<6)
                {
                    var open=ActionButton(detail+Label(other),()=>Move(other));
                    open.HorizontalContentAlignment=HorizontalAlignment.Left;
                    open.ToolTip=Label(other);
                    content.Children.Add(open);
                }
                else content.Children.Add(Subtle(detail+link.Label));
            }
            content.Children.Add(Text(TextOf("已知方案引用"),16));
            if(current.Uses.Length==0)content.Children.Add(Subtle(TextOf("当前可见方案中没有匹配记录。")));
            foreach(var plan in current.Uses)
                content.Children.Add(Subtle(plan.Title+"  ·  #"+plan.Position+"  ·  "+(plan.Chosen?TextOf("确定"):TextOf("备选"))+
                    (plan.Changed?"  ·  "+TextOf("证据有变"):"")));
            content.Children.Add(Text(TextOf("文件历史"),16));
            foreach(var version in current.History)
            {
                var status=version.Revision==root.Rev?TextOf("当前版本"):version.Status!="available"?TextOf("当时不可用"):
                    !version.Known?TextOf("未核实内容"):version.SameInputs?TextOf("内容一致"):
                    version.SameMain?TextOf("外部依赖有变"):TextOf("内容不同");
                content.Children.Add(Subtle("#"+version.Revision+"   ·   "+version.Format+"   ·   "+Workspace.SizeText(version.Bytes)+"   ·   "+status));
            }
            content.Children.Add(Subtle(TextOf("历史仅记录证据。要改用仍存在的版本，请关联该文件并将它设为优先版本。")));
            if(current.Truncated)content.Children.Add(Text(TextOf("显示数量已达上限，未列出所有关系。")));
            if(dialog.Content is ScrollViewer scroll)scroll.ScrollToTop();
        }
        Render();
    }
}
