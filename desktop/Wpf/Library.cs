using System.Windows;
using System.Windows.Controls;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    async void ManageSources(object sender,RoutedEventArgs e) => await RunAsync(ManageAsync);
    static string SourceStatus(SourceItem source) => source.State switch
    {
        "active" when source.CanContinue=>SavedProgress(source),
        "disabled"=>TextOf("已解除链接"),"offline"=>TextOf("目录离线"),"review"=>TextOf("原件身份待核对"),
        _=>source.Phase switch
        {
            "ready"=>TextOf("已链接，待扫描"),"paused"=>TextOf("上次扫描暂停"),"scanning"=>TextOf("扫描中"),
            "complete"=>TextOf("已扫描"),_=>TextOf("待核对")
        }
    };
    public async Task ManageAsync()
    {
        await Model.LoadSourcesAsync();
        if(!Model.Local || !IsLoaded)return;
        var box=new StackPanel();
        if(Model.LocalFolder is {} path)
        {
            box.Children.Add(Text(TextOf("当前资料库"),18));
            var folder=new TextBox{IsReadOnly=true,Text=path,TextWrapping=TextWrapping.Wrap};
            System.Windows.Automation.AutomationProperties.SetName(folder,TextOf("资料库位置"));
            box.Children.Add(folder);
            if(Model.Storage() is {} size)
                box.Children.Add(Text(Phrase($"主库 {size.Catalog/1048576d:N1} MiB    索引缓存 {size.Derived/1048576d:N1} MiB    磁盘可用 {size.Free/1073741824d:N1} GiB"),13));
        }
        if(Model.CanUseExtensions)box.Children.Add(ActionButton(TextOf("管理只读扩展"),ExtensionsClick));
        var active=Model.Sources.Where(s=>s.State!="disabled").ToArray();
        var detached=Model.Sources.Where(s=>s.State=="disabled").ToArray();
        box.Children.Add(Text(Phrase($"已链接的目录   {active.Length}"),20));
        box.Children.Add(Text(TextOf("暂停会保存进度并保留目录范围。要改为只链接子目录，请先解除父目录的链接。"),13));
        var w=Sheet(TextOf("拾景 · 来源与备份"),720,680,box);
        if(active.Length==0)box.Children.Add(Text(TextOf("还没有已链接的目录。")));
        var history=new StackPanel();
        foreach(var item in active.Concat(detached))
        {
            var row=new DockPanel{Margin=new Thickness(8,6,8,6)};
            var buttons=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(buttons,Dock.Right);
            row.Children.Add(buttons);
            var current=Model.Scanning && Model.ScanSource==item.SourceId;
            if(current)buttons.Children.Add(ActionButton(TextOf("暂停并保留"),(_,_)=>{Model.PauseScan();w.Close();}));
            else if(item.State=="active" && item.Phase!="scanning")
                buttons.Children.Add(ActionButton(item.CanContinue?TextOf("继续处理"):TextOf("重新扫描"),
                    async (_,_)=>{w.Close();await RunAsync(()=>Model.ResumeSourceAsync(item));}));
            if(item.State=="active")buttons.Children.Add(ActionButton(TextOf("管理资产包"),async (_,_)=>{
                w.Close();await RunAsync(()=>PackSettingsAsync(item.SourceId));
            }));
            if(item.State!="active")buttons.Children.Add(ActionButton(TextOf("重新连接"),async (_,_)=>{
                w.Close();
                await AskReconnectAsync(item);
            }));
            if(item.State!="disabled")buttons.Children.Add(ActionButton(TextOf("解除链接…"),(_,_)=>{
                w.Close();
                ConfirmDetach(item);
            }));
            buttons.IsEnabled=!Model.Scanning || current;
            var details=new StackPanel();
            details.Children.Add(Text(Model.LabelFor(item.SourceId),16));
            var status=Text(current?Model.ScanStage:SourceStatus(item),13);
            status.Foreground=(System.Windows.Media.Brush)FindResource(item.CanContinue || current?"Accent":"Subtle");
            details.Children.Add(status);
            row.Children.Add(details);
            row.ToolTip=LayoutKind(item.Layout)+"   ·   "+item.SourceId[^6..];
            var area=item.State=="disabled"?history:box;
            area.Children.Add(new Border{Child=row,CornerRadius=new(7),Background=(System.Windows.Media.Brush)FindResource("Panel"),Margin=new(4,4,4,2)});
        }
        if(detached.Length>0)
            box.Children.Add(new Expander{Header=Phrase($"已解除的目录   {detached.Length}"),Content=history,
                Foreground=Foreground,Margin=new(5,9,0,12)});
        box.Children.Add(new Border{Height=1,Background=(System.Windows.Media.Brush)FindResource("Panel"),Margin=new(5,10,5,9)});
        box.Children.Add(Text(TextOf("备份本机资料"),18));
        box.Children.Add(Text(TextOf("备份包含来源记录、预览、收藏、更正、方案和本机核验凭据。请在同一 Windows 账户下恢复，并单独保留原始资产。")));
        box.Children.Add(ActionButton(TextOf("创建独立备份"),async (_,_)=>{
            w.Close();
            await RunAsync(async ()=>{
                var backup=await Model.BackupAsync();
                MessageBox.Show(this,Phrase($"已核对备份。请保留当前 LibraryData 中的整个备份目录。\n\nBackups\\{backup.Folder}"),TextOf("备份完成"));
            });
        }));
    }
    async Task ReconnectAsync(SourceItem source)
    {
        await RunAsync(async ()=>{
            try{await Model.SetSourceAsync(source,true);}
            catch(CoreError error) when(error.Code=="RevisionConflict")
            {
                await Model.LoadSourcesAsync();
                Model.Notify(TextOf("目录范围重叠或状态已变化。请先解除冲突的链接，再重新连接。"));
            }
        });
    }
    void PauseScan(object sender,RoutedEventArgs e)=>Model.PauseScan();
    async void ChooseFolder(object sender,RoutedEventArgs e)
    {
        if (!Model.Local) return;
        var folder=new Microsoft.Win32.OpenFolderDialog {Title=TextOf("选择要仅链接的资产目录"),Multiselect=false,AddToRecent=false};
        if (folder.ShowDialog(this)!=true) return;
        await RunAsync(()=>InspectSourceAsync(folder.FolderName));
    }
    static string LayoutKind(string layout) => layout switch
    {
        "plugin"=>TextOf("插件根"), "project"=>TextOf("工程根"), "content"=>TextOf("Content 目录"), "container"=>TextOf("含 Content 的目录"),
        "ambiguous"=>TextOf("发现多个描述文件，工程归属待核对"), _=>TextOf("散包或外层目录，挂载待核对")
    };
    public async Task InspectSourceAsync(string path)
    {
        var state=await Model.CheckSourceAsync(path);
        if(!IsLoaded || !Model.Local) return;
        var box=new StackPanel();
        box.Children.Add(Text(TextOf("仅链接  ·  ")+state.Name,20));
        box.Children.Add(Text(path));
        box.Children.Add(Text(Phrase($"{LayoutKind(state.Layout)}   /   顶层 {state.Nested} 个子目录，{state.Loose} 个包文件。")));
        box.Children.Add(Text(TextOf("只检查这个目录及其子目录。保留原始位置，预览与选材保存在本机。不会运行脚本或写入工程。")));
        if(state.Ignored>0) box.Children.Add(Text(Phrase($"顶层有 {state.Ignored} 个程序、链接、缓存或不可读项，将跳过。")));
        if(state.RelatedSource!=null)await Model.LoadSourcesAsync();
        var related=Model.Sources.FirstOrDefault(s=>s.SourceId==state.RelatedSource);
        var note=state.Relation switch
        {
            "Distinct"=>"","SameName"=>TextOf("已有同名来源，将作为独立来源保留。"),
            "Duplicate" when related?.State=="disabled"=>TextOf("这个目录已解除链接。重新连接可沿用原来的来源记录。"),
            "Nested" when related!=null=>Phrase($"与「{Model.LabelFor(related.SourceId)}」的范围重叠。暂停仍保留范围。解除该链接后，可重新核对所选目录。"),
            "Duplicate"=>TextOf("这个目录已经登记。请回到来源列表查看。"),"Nested"=>TextOf("与已登记来源存在包含关系，请选择互不重叠的目录。"),
            _=>TextOf("无法确认目录边界。")
        };
        if(note!="")box.Children.Add(Text(note));
        var w=Sheet(TextOf("拾景 · 核对来源"),576,500,box);
        bool submitted=false;
        w.Closed+=async (_,_)=>{
            if(submitted) return;
            try {await Model.CancelSourceAsync(state);}
            catch(Exception){Model.Notify(TextOf("已关闭，未发送确认。"));}
        };
        var buttons=new WrapPanel();
        var single=new CheckBox{Content=TextOf("将整个目录作为一个包"),Margin=new Thickness(5,4,5,8)};
        var watch=new CheckBox{Content=TextOf("自动检查新增和变化的资产"),IsChecked=true,Margin=new Thickness(5,0,5,10)};
        if(state.Relation is "Distinct" or "SameName")
        {
            box.Children.Add(Text(TextOf("默认自动识别多个资产包，不移动原件。"),13));
            box.Children.Add(single);box.Children.Add(watch);
        }
        box.Children.Add(buttons);
        if(state.Relation is "Distinct" or "SameName")
        {
            var confirm=ActionButton(TextOf("确认仅链接"),async (_,_)=>{
                if(submitted) return;
                submitted=true;
                w.Close();
                await RunAsync(async ()=>{
                    var first=Model.Sources.All(s=>s.State!="active");
                    var draft=draftRevision;
                    var id=await Model.LinkSourceAsync(state);
                    if(single.IsChecked==true)
                        await Model.ApplyPacksAsync(Workspace.PackEdit(await Model.ReadPackSettingsAsync(id),"single"),true);
                    if(watch.IsChecked!=true)
                        await Model.ApplyPacksAsync(Workspace.PackEdit(await Model.ReadPackSettingsAsync(id),"manual"),true);
                    deferred=true;
                    UpdateTools();
                    await Model.ScanAsync(id);
                    if(first && draft==draftRevision && IsLoaded && Query.Text.Length==0 &&
                        Model.Detail==null && Model.Sources.Any(s=>s.SourceId==id && s.PackCount>1 && !s.CanContinue))
                        await StartPacksAsync();
                });
            });
            confirm.Style=(Style)FindResource("Primary");
            buttons.Children.Add(confirm);
        }
        if(related!=null && state.Relation=="Nested" && related.State!="disabled")
        {
            buttons.Children.Add(ActionButton(TextOf("解除冲突链接…"),(_,_)=>{
                w.Close();
                ConfirmDetach(related,path);
            }));
        }
        else if(related!=null && state.Relation=="Duplicate")
        {
            if(related.State!="active")
                buttons.Children.Add(ActionButton(TextOf("重新连接"),async (_,_)=>{w.Close();await AskReconnectAsync(related);}));
            else if(related.CanContinue)
                buttons.Children.Add(ActionButton(TextOf("继续处理"),async (_,_)=>{w.Close();await RunAsync(()=>Model.ResumeSourceAsync(related));}));
            else buttons.Children.Add(ActionButton(TextOf("管理来源与备份"),async (_,_)=>{w.Close();await RunAsync(ManageAsync);}));
        }
        buttons.Children.Add(ActionButton(TextOf("取消"),(_,_)=>w.Close()));
    }
}
