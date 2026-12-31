using Avalonia.Controls;
using Avalonia.Threading;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

// The menu exists only after a user asks for background operation. It has no
// installer, auto-start entry, persistent setting or independent library owner.
internal sealed record BackgroundCommands(Action Restore,Action Progress,Action Hold,Action Resume,Action Quit);

internal sealed class SessionTray : IDisposable
{
    readonly TrayIcon icon;

    internal static WindowIcon LoadMark()
    {
        using var input=typeof(StudioApp).Assembly.GetManifestResourceStream("SceneTrove.Tray.ico")
            ?? throw new InvalidDataException("missing tray icon");
        return new WindowIcon(input);
    }

    internal static NativeMenu CreateMenu(BackgroundCommands actions)
    {
        var menu=new NativeMenu();
        void Add(string label,Action action)
        {
            var item=new NativeMenuItem(label);
            item.Click+=(_,_)=>Dispatcher.UIThread.Post(action);
            menu.Items.Add(item);
        }
        Add(Say("打开拾景","Open SceneTrove"),actions.Restore);
        Add(Say("查看任务进度","View task progress"),actions.Progress);
        menu.Items.Add(new NativeMenuItemSeparator());
        Add(Say("暂停后台任务","Pause background work"),actions.Hold);
        Add(Say("继续扫描和索引","Resume scans and indexing"),actions.Resume);
        menu.Items.Add(new NativeMenuItemSeparator());
        Add(Say("退出拾景","Quit SceneTrove"),actions.Quit);
        return menu;
    }

    internal SessionTray(BackgroundCommands actions)
    {
        if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
        var mark=LoadMark();
        var menu=CreateMenu(actions);
        icon=new TrayIcon();
        try
        {
            icon.IsVisible=false;
            icon.Icon=mark;
            icon.ToolTipText=Say("拾景 · 后台运行","SceneTrove · Running in the background");
            icon.Menu=menu;
            icon.Clicked+=(_,_)=>Dispatcher.UIThread.Post(actions.Restore);
            icon.IsVisible=true;
        }
        catch {icon.Dispose();throw;}
    }

    public void Dispose()
    {
        icon.IsVisible=false;
        icon.Dispose();
    }
}
