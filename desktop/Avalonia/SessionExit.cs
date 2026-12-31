using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SceneTrove.ApplicationContracts;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class StudioWindow
{
    enum Choice { Cancel, Background, Quit }
    internal Func<BackgroundCommands,IDisposable> StartTray {get;set;}=actions=>new SessionTray(actions);
    internal bool InTray=>tray!=null;
    IDisposable? tray;
    bool taskButton,wasOnTaskbar;
    WindowState priorState;

    static async Task<Choice> ReviewExitAsync(Window owner,PendingWork[] rows)
    {
        var title=Say("仍有未完成的任务","Work in progress");
        var dialog=new Window
        {
            Title=title,Width=Math.Clamp(owner.Bounds.Width-60,520,670),Height=Math.Clamp(235+rows.Length*90,325,Math.Max(325,Math.Min(580,owner.Bounds.Height-48))),
            MinWidth=500,MinHeight=320,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner
        };
        var panel=new DockPanel {Margin=new Thickness(24,20)};
        var count=rows.Sum(r=>r.Count);
        var header=Stack(new TextBlock {Text=Say($"退出前请核对 {count} 项任务",$"Review pending work ({count})"),
            FontSize=21,FontWeight=FontWeight.SemiBold},
            Text(Say("后台继续会收起到托盘，保留当前授权。退出后停止接单并关闭连接。",
                "Background mode keeps current access active in the tray. Quitting closes client connections."),true));
        DockPanel.SetDock(header,Dock.Top);
        panel.Children.Add(header);
        var cancel=Button(Say("取消","Cancel"),()=>dialog.Close(Choice.Cancel));
        cancel.IsCancel=true;
        var controls=Line(cancel,
            Button(Say("后台继续运行","Keep running"),()=>dialog.Close(Choice.Background)),
            Button(Say("退出拾景","Quit SceneTrove"),()=>dialog.Close(Choice.Quit),true));
        controls.HorizontalAlignment=HorizontalAlignment.Right;
        controls.Margin=new(0,15,0,0);
        DockPanel.SetDock(controls,Dock.Bottom);
        panel.Children.Add(controls);
        var list=Stack();
        foreach(var row in rows)
        {
            var titleLine=Text(row.Name+"    ·    "+row.Status);
            titleLine.FontWeight=FontWeight.SemiBold;
            list.Children.Add(new Border
            {
                Padding=new Thickness(14,12),CornerRadius=new CornerRadius(6),
                Background=Brush.Parse("#303136"),Child=Stack(titleLine,Text(row.OnExit,true))
            });
        }
        panel.Children.Add(new ScrollViewer {Content=list,Margin=new(0,18,0,0)});
        dialog.Content=panel;
        dialog.Opened+=(_,_)=>cancel.Focus();
        return await dialog.ShowDialog<Choice>(owner);
    }

    void ClearTray()
    {
        var old=tray;
        tray=null;
        old?.Dispose();
    }

    void RestoreWindow()
    {
        if(tray==null || stopped)return;
        ShowInTaskbar=wasOnTaskbar;
        WindowState=priorState==WindowState.Minimized?WindowState.Normal:priorState;
        Show();
        Activate();
        ClearTray();
    }

    async void TrayAction(Func<Task> action,bool visible)
    {
        if(tray==null || closing || stopped || taskButton)return;
        taskButton=true;
        try
        {
            if(visible)RestoreWindow();
            await Model.RunAsync(action);
            if(Model.HasAlert)RestoreWindow();
        }
        finally {taskButton=false;}
    }

    internal void ToTray()
    {
        if(stopped || tray!=null || !IsVisible)return;
        try
        {
            var commands=new BackgroundCommands(
                RestoreWindow,()=>TrayAction(library.TasksAsync,true),
                ()=>TrayAction(Model.HoldBackgroundAsync,false),
                ()=>TrayAction(Model.ContinueBackgroundAsync,false),
                ()=>{if(tray!=null && !closing && !stopped){RestoreWindow();Close();}});
            wasOnTaskbar=ShowInTaskbar;
            priorState=WindowState;
            tray=StartTray(commands)??throw new InvalidOperationException();
            Hide();
            ShowInTaskbar=false;
        }
        catch
        {
            ShowInTaskbar=wasOnTaskbar;
            if(!IsVisible)Show();
            ClearTray();
            Model.Inform(Say("无法创建托盘入口，已保留主窗口。","The tray is unavailable. The window remains open."));
        }
    }

    async void OnClosing(object? sender,WindowClosingEventArgs e)
    {
        var finish=StopSession;
        if(stopped || finish==null)return;
        e.Cancel=true;
        if(closing)return;
        closing=true;
        bool resume=timer.IsEnabled;
        timer.Stop();
        try
        {
            // A close notification is synchronous. Leave its call stack before opening a dialog or closing again.
            await Dispatcher.UIThread.InvokeAsync(()=>{}, DispatcherPriority.Background);
            RestoreWindow();
            var rows=await Model.PendingAsync();
            if(rows.Length==0 && Model.Access is IClientWork calls && !calls.TryDisableIfIdle())
                rows=await Model.PendingAsync();
            if(rows.Length>0)
            {
                var choice=await ReviewExitAsync(this,rows);
                if(choice==Choice.Background){ToTray();return;}
                if(choice!=Choice.Quit)return;
            }
            IsEnabled=false;
            Model.Access.Disable();
            await finish();
            stopped=true;
            Close();
        }
        catch(Exception)
        {
            Model.Inform(Say("未能核实任务状态。请检查任务中心和回执。","Could not confirm the task state. Review tasks and receipts."));
            IsEnabled=true;
        }
        finally
        {
            closing=false;
            if(!stopped && resume)timer.Start();
        }
    }
}
