using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;

namespace Shijing.Wpf;

public partial class MainWindow
{
    SourceItem? currentWork;

    static string SavedProgress(SourceItem source)
    {
        if(source.Phase=="ready")return TextOf("已链接，等待首次扫描。");
        if(source.Phase=="failed")return TextOf("处理未完成，请核对来源后重试。");
        if(source.Phase=="paused")
            return Phrase($"已检查 {source.Seen:N0} 项。继续时将复核目录并复用已保存的结果。");
        if(source.PendingPackages>0)
            return Phrase($"资产解析剩余 {source.PendingPackages:N0} / {source.Files:N0} 份。已完成的结果已保存。");
        if(source.PendingPreviews>0)
            return Phrase($"预览核对剩余 {source.PendingPreviews:N0} / {source.Files:N0} 份。已完成的结果已保存。");
        return TextOf("等待扫描");
    }

    void RefreshActivity()
    {
        if(!IsInitialized || Model==null)return;
        currentWork=Model.Scanning?Model.Sources.FirstOrDefault(s=>s.SourceId==Model.ScanSource):
            Model.Sources.FirstOrDefault(s=>s.CanContinue);
        bool active=Model.Scanning;
        SourceProgress.Visibility=Visible(Model.Local && (active || currentWork!=null));
        SmartProgress.Visibility=Visible(Model.Local && !active && Model.IntelligenceNote.Length>0);
        HoldIndex.Visibility=Visible(Model.CanHoldIndex);
        var waiting=Model.Sources.Count(s=>s.CanContinue && (!active || Model.ScanSource!=s.SourceId));
        var count=waiting+(active?1:0)+(Model.ObservedIndex?.Running==true || Model.CanHoldIndex?1:0);
        TaskButton.Badge=count>0?count.ToString():null;
        TaskButton.Active=count>0;
        if(SourceProgress.Visibility!=Visibility.Visible)return;
        Pause.Visibility=Visible(active);
        Pause.IsEnabled=Model.CanPauseScan;
        ContinueSource.Visibility=Visible(!active);
        ContinueSource.Content=currentWork?.Phase=="failed"?TextOf("重新核对"):TextOf("继续处理");
        DetachSource.IsEnabled=currentWork!=null && !Model.PauseRequested;
        WorkStep.Text=active?(Model.PauseRequested?TextOf("正在暂停"):Model.ScanStage):
            currentWork?.Phase=="ready"?TextOf("等待扫描"):currentWork?.Phase=="failed"?TextOf("处理未完成"):TextOf("来源已暂停");
        WorkSource.Text=currentWork==null?"":Model.LabelFor(currentWork.SourceId);
        WorkSource.ToolTip=WorkSource.Text;
        WorkHint.Text=active?(Model.PauseRequested?TextOf("正在保存当前批次，链接会保留。"):Model.ScanSummary):
            SavedProgress(currentWork!);
        WorkStep.Foreground=(Brush)FindResource(active?"Accent":"Warning");
        DetachSource.ToolTip=TextOf("只从本库移出，释放目录范围。原文件不变。");
    }
    async void HoldIndexClick(object sender,RoutedEventArgs e)=>await RunAsync(Model.HoldIndexAsync);
    async void ContinueClick(object sender,RoutedEventArgs e)
    {
        if(currentWork is {CanContinue:true} item && !Model.Scanning)
            await RunAsync(()=>Model.ResumeSourceAsync(item));
    }
    void DetachClick(object sender,RoutedEventArgs e)
    {
        if(currentWork is {} item)ConfirmDetach(item);
    }

    void ConfirmDetach(SourceItem item,string? recheck=null)
    {
        var startedHere=Model.Scanning && Model.ScanSource==item.SourceId;
        var operation=Model.ScanOperation;
        string label=Model.LabelFor(item.SourceId);
        var content=new StackPanel();
        content.Children.Add(Text(Phrase($"解除「{label}」的链接？"),20));
        content.Children.Add(Text(TextOf("该来源的物件将退出当前库，原文件、收藏和方案记录会保留。重新连接后需要复核目录。")));
        content.Children.Add(Text(TextOf("解除后可以单独链接子目录。新来源不会自动继承旧来源的选材。")));
        var dialog=Sheet(TextOf("确认解除链接"),548,350,content);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,14,0,0)};
        var cancel=ActionButton(TextOf("取消"),(_,_)=>dialog.Close());
        cancel.IsCancel=true;
        actions.Children.Add(cancel);
        var ok=ActionButton(TextOf("确认解除链接"),async (sender,_)=>{
            ((Button)sender).IsEnabled=false;
            dialog.Close();
            await RunAsync(async ()=>{
                var owner=startedHere && Model.ScanSource==item.SourceId && Model.Scanning && Model.ScanOperation==operation;
                if(owner)await Model.PauseAndWaitAsync();
                if(!IsLoaded || !Model.Local)return;
                await Model.LoadSourcesAsync();
                var fresh=Model.Sources.FirstOrDefault(s=>s.SourceId==item.SourceId);
                if(fresh==null || fresh.State!=item.State || Model.Scanning ||
                   (!startedHere && fresh.Revision!=item.Revision) ||
                   (startedHere && fresh.Revision!=item.Revision &&
                    (!ulong.TryParse(fresh.Revision,out var next) || !ulong.TryParse(item.Revision,out var old) || next<=old || next-old!=1)))
                {
                    Model.Notify(TextOf("来源已变化，请重新核对后再解除链接。"));
                    return;
                }
                await Model.SetSourceAsync(fresh,false);
                Model.OfferedReconnect(fresh.SourceId);
                deferred=false;
                UpdateTools();
                if(recheck!=null && Model.Local && IsLoaded)await InspectSourceAsync(recheck);
            });
        });
        ok.Name="ConfirmDetach";
        ok.Foreground=(Brush)FindResource("Warning");
        actions.Children.Add(ok);
        content.Children.Add(actions);
        cancel.Focus();
    }
}
