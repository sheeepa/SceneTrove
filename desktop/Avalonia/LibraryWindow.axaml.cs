using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SceneTrove.Contracts;
using SceneTrove.StudioHost;
using SceneTrove.Kernel;
using SceneTrove.Presentation;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class LibraryWindow : Window
{
    readonly LibraryStart start;
    readonly string? account;
    readonly Func<LibraryChoice, Task> launch;
    bool busy;

    public LibraryWindow(LibraryStart start, Func<LibraryChoice, Task> launch,string? account=null)
    {
        InitializeComponent();
        this.start = start;
        this.account=account;
        this.launch = launch;
        Opened += (_, _) =>
        {
            start.Initialize();
            Render();
        };
        Closing += (_, e) => e.Cancel = busy;
    }

    void Render()
    {
        var labels = new StudioLabels();
        RestoreAction.Content = Say("迁移或恢复…","Migrate or restore…");
        DataContext = labels;
        var existing = start.Choice?.ExistingId != null;
        Headline.Text = existing ? Say("打开你的资料库", "Open your library") : Say("选择资料库的位置", "Choose a home for your library");
        Intro.Text = Say("资料库保存缩略图、索引和选材记录。打开后再链接素材总目录，原件保留在原位。请为本版选择独立位置。",
            "This folder holds previews, indexes and selections. Link your source folders later. Keep this library separate from earlier versions.");
        var path = start.Choice?.Folder ?? start.Parent;
        Location.Text = path;
        ToolTip.SetTip(Location, path);
        Notice.Text = start.Message;
        Proceed.IsEnabled = start.Choice != null;
        Proceed.Content = existing ? labels.Open : labels.Create;
    }

    async Task StartAsync()
    {
        if (busy || start.Choice is not {} choice) return;
        busy = true;
        Actions.IsEnabled = false;
        Notice.Text = Say("正在核对资料库…", "Checking library…");
        try
        {
            await launch(choice);
            busy = false;
            Close();
        }
        catch (ReadFailure e) when(e.Code=="upgrade_declined")
        {
            Notice.Text=Say("已取消升级，保留旧版资料库。","Upgrade cancelled. The previous library is preserved.");
        }
        catch (Exception)
        {
            Notice.Text = Say("资料库未能打开。请检查本版标记、读写权限、磁盘空间或是否已有窗口占用。原有资料已保留。",
                "Unable to open the library. Check the version, permissions, free space and other open windows. Existing files were preserved.");
        }
        finally { busy = false; Actions.IsEnabled = true; }
    }

    async Task ChooseAsync(bool existing)
    {
        try
        {
            var folder = await Dialogs.FolderAsync(this, existing ? Say("选择本版 LibraryData", "Choose this version’s LibraryData") :
                Say("选择新资料库的上级目录", "Choose a parent folder"));
            if (folder == null) return;
            start.Select(folder, existing);
            Render();
        }
        catch (Exception) { Notice.Text = Say("未能读取目录，请选择可访问的本机位置。", "Choose an accessible local folder."); }
    }

    void SwitchLanguage(object? sender, RoutedEventArgs args)
    {
        Language.Set(!InterfaceText.IsEnglish);
        start.Relabel();
        Render();
    }

    async void Recovery(object? sender,RoutedEventArgs e)
    {
        if(busy)return;
        busy=true;
        Actions.IsEnabled=false;
        try
        {
            var folder=await MigrationDialogs.RunAsync(this,account);
            if (folder!=null) { start.Select(folder,true); Render(); }
        }
        catch (ReadFailure error)
        {
            Notice.Text=error.Code switch
            {
                "busy" or "library_busy"=>Say("该库仍在使用。请关闭同一资料库的其他窗口再试。","This library is in use. Close its other windows before restoring."),
                "archive_changed" or "invalid_archive" or "unsafe_zip" or "invalid_zip" or "invalid_backup"=>
                    Say("迁移包内容未通过核验。请保留源文件并与导出时的摘要核对。","The migration archive failed verification. Keep it and compare the digest with the export receipt."),
                "conflict"=>Say("目标已存在。请另选新位置。","This destination exists. Choose a new location."),
                "legacy_journal"=>Say("旧库仍有日志，请用旧版备份后选择单次备份目录。","Use the old app to back up its library, then select the individual backup."),
                "close_legacy_library"=>Say("请关闭该资料库的旧程序再试。","Close the previous app and try again."),
                _=>Say("未能完成迁移，请保留现场并核对原库。","Migration stopped. Preserve both folders and review the source.")+"  "+error.Code
            };
        }
        catch(Exception) { Notice.Text=Say("目标位置或备份不可用，请选择新的空白位置并检查权限。","Choose an empty destination and check permissions and the backup."); }
        finally {busy=false;Actions.IsEnabled=true;}
    }

    async void Launch(object? sender, RoutedEventArgs args) => await StartAsync();
    async void Open(object? sender, RoutedEventArgs args) => await ChooseAsync(true);
    async void Pick(object? sender, RoutedEventArgs args) => await ChooseAsync(false);
}
