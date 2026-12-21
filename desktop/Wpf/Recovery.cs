using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    readonly DispatcherTimer feedbackDelay=new(){Interval=TimeSpan.FromSeconds(7)};
    RecoveryInfo? announced;
    void ConfigureRecovery()
    {
        // Routed text commands reach their editor before this window. Never consume
        // an editor's undo, even when its native buffer currently has no changes.
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo,
            (sender,args)=>{
                if(args.OriginalSource is TextBoxBase || composing)return;
                args.Handled=true;
                UndoClick(sender,args);
            },
            (_,args)=>{
                if(args.OriginalSource is TextBoxBase || composing)return;
                args.CanExecute=Model.CanUndo;
                args.Handled=true;
            }));
        feedbackDelay.Tick+=(_,_)=>{
            feedbackDelay.Stop();
            if(Model.Feedback is FeedbackKind.Undo or FeedbackKind.Completed)Model.HideFeedback();
        };
        Closed+=(_,_)=>feedbackDelay.Stop();
        Model.PropertyChanged+=(_,change)=>{
            if(change.PropertyName is nameof(Model.Feedback) or nameof(Model.MostRecent) or nameof(Model.FeedbackText)
               or nameof(Model.Saving) or nameof(Model.PendingOperation) or nameof(Model.Online) or nameof(Model.Desk))
            {
                RenderFeedback();
                if(change.PropertyName==nameof(Model.PendingOperation))UpdateTools();
            }
        };
    }
    void RenderFeedback()
    {
        var kind=Model.Feedback;
        bool pending=kind==FeedbackKind.Unknown;
        FeedbackBar.Visibility=Visible(kind!=FeedbackKind.None && Model.Online);
        RecentFooter.Visibility=Visible(Model.MostRecent!=null || Model.ReconnectSource!=null || pending);
        UndoRecent.Visibility=Visible(kind==FeedbackKind.Undo);
        UndoRecent.IsEnabled=Model.CanUndo;
        CheckReceipt.Visibility=Visible(pending);
        CheckReceipt.IsEnabled=!Model.Saving && Model.PendingOperation!=null;
        DismissNotice.Visibility=Visible(!pending);
        RestoreLink.Visibility=Visible(kind==FeedbackKind.Reconnect);
        FeedbackMessage.Foreground=(Brush)FindResource(kind is FeedbackKind.Unknown or FeedbackKind.Conflict?"Warning":"Ink");
        FeedbackMessage.Text=Model.FeedbackText;
        if(kind is FeedbackKind.Undo or FeedbackKind.Completed)
        {
            if(announced!=Model.MostRecent || !feedbackDelay.IsEnabled)
            {
                announced=Model.MostRecent;
                feedbackDelay.Stop();feedbackDelay.Start();
            }
        }
        else feedbackDelay.Stop();
    }
    void DismissNoticeClick(object sender,RoutedEventArgs e)=>Model.HideFeedback();
    async void CheckReceiptClick(object sender,RoutedEventArgs e)=>await RunAsync(Model.ReconcileAsync);
    async void UndoClick(object sender,RoutedEventArgs e)
    {
        if(!Model.CanUndo)return;
        var restoreQuery=Model.LastWasCondition;
        long before=draftRevision;
        await RunAsync(async ()=>{
            if(await Model.UndoAsync() && restoreQuery)
            {
                if(before==draftRevision)Query.Text=Model.KeptModifier??Model.Filter.Name;
                SyncIntent();
                Restore();
            }
        });
        UpdateTools();
        RenderFeedback();
    }
    void RecentActions(object sender,RoutedEventArgs e)
    {
        var panel=new StackPanel();
        panel.Children.Add(Text(TextOf("最近操作"),20));
        var window=Sheet(TextOf("拾景 · 最近操作"),515,375,panel);
        if(Model.PendingOperation!=null)
        {
            panel.Children.Add(Text(TextOf("上次写入结果待核对。已保留操作号，不会自动重发。")));
            panel.Children.Add(ActionButton(TextOf("核对回执"),(_,args)=>{window.Close();CheckReceiptClick(sender,args);}));
            return;
        }
        var recent=Model.MostRecent;
        if(recent!=null)
        {
            panel.Children.Add(Text(recent.Title+"   ·   "+recent.When.ToString("HH:mm:ss"),16));
            panel.Children.Add(Text(recent.Summary));
            var undo=ActionButton(TextOf("撤销"),(_,args)=>{
                window.Close();
                if(ReferenceEquals(recent,Model.MostRecent))UndoClick(sender,args);
                else Model.Notify(TextOf("资料已变化，请核对最新记录。"));
            });
            undo.IsEnabled=Model.CanUndo;
            panel.Children.Add(undo);
        }
        else panel.Children.Add(Text(TextOf("本窗口暂时没有可撤销的操作。")));
        if(Model.ReconnectSource is {} id && Model.Sources.Any(s=>s.SourceId==id && s.State=="disabled"))
            panel.Children.Add(ActionButton(TextOf("重新连接…"),(_,args)=>{window.Close();RestoreLinkClick(sender,args);}));
        panel.Children.Add(Text(TextOf("只撤销本窗口最后一次可恢复的操作。方案使用保存版本。重新连接需要单独确认。"),13));
    }

    async void RestoreLinkClick(object sender,RoutedEventArgs e)
    {
        if(Model.Sources.SingleOrDefault(s=>s.SourceId==Model.ReconnectSource && s.State=="disabled") is {} link)
            await AskReconnectAsync(link);
        else Model.Notify(TextOf("来源已变化，请重新打开任务中心。"));
    }
    Task AskReconnectAsync(SourceItem source)=>RunAsync(async ()=>{
        await Model.LoadSourcesAsync();
        if(!IsLoaded || !Model.Local)return;
        if(Model.Sources.SingleOrDefault(s=>s.SourceId==source.SourceId)!=source || source.State=="active")
        {
            Model.Notify(TextOf("来源已变化，请重新打开任务中心。"));return;
        }
        var pane=new StackPanel();
        pane.Children.Add(Text(Phrase($"重新连接「{Model.LabelFor(source.SourceId)}」？"),18));
        pane.Children.Add(Text(TextOf("将重新核对原始目录身份、父子范围和文件变化。仅恢复原身份的记录，不移动原件。")));
        pane.Children.Add(Text(TextOf("路径已替换、目录离线或有重叠来源时将停止。")));
        var confirm=Sheet(TextOf("重新连接"),518,326,pane);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=ActionButton(TextOf("取消"),(_,_)=>confirm.Close());
        actions.Children.Add(cancel);
        var accept=ActionButton(TextOf("确认重新连接"),async (s,_)=>{
            ((Button)s).IsEnabled=false;
            confirm.Close();
            await ReconnectAsync(source);
            if(Model.Sources.Any(item=>item.SourceId==source.SourceId && item.State=="active"))Model.HideFeedback();
        });
        accept.Style=(Style)FindResource("Primary");
        actions.Children.Add(accept);
        pane.Children.Add(actions);
        cancel.Focus();
    });
}
