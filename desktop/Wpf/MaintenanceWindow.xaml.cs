using Microsoft.Win32;
using Shijing.Contracts;
using Shijing.Presentation;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Shijing.Wpf;

public partial class MaintenanceWindow:Window
{
    readonly Installation model;
    bool removing;
    public bool Busy=>model.Busy;
    public InstallationResult? Result=>model.Completed;
    public bool Awaiting=>model.Pending!=null;
    public MaintenanceWindow(Installation model,string parent)
    {
        this.model=model;
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        DirectoryBox.Text=parent;
        Build.Text="Windows  ·  "+model.Version;
        Closing+=(_,e)=>{if(Busy)e.Cancel=true;};
        Update();
    }
    InstallationTask Kind=>removing?InstallationTask.Remove:
        Earlier.IsChecked==true?InstallationTask.CopyLibrary:Backup.IsChecked==true?InstallationTask.RestoreBackup:InstallationTask.New;
    static Visibility ShowIf(bool value)=>value?Visibility.Visible:Visibility.Collapsed;
    void LanguageClick(object sender,RoutedEventArgs e)
    {
        if(Busy)return;
        bool saved=LanguageSession.Switch();
        Update();
        if(!saved)Info.Text=IsEnglish?"Language changed for this session only.":"本次会话已切换语言，未能保存偏好。";
    }
    void Update()
    {
        SwitchLanguage.Content=LanguageSession.Target;
        bool full=model.Version=="1.0.0-beta.12";
        Build.Text=(full?TextOf("智能完整版"):model.SupportsMenu?TextOf("轻量版"):"Windows")+"  ·  "+model.Version;
        SwitchLanguage.IsEnabled=!Busy;
        var pending=Awaiting;
        var completed=Result;
        var path=model.Target(DirectoryBox.Text);
        bool upgrade=Kind is InstallationTask.CopyLibrary or InstallationTask.RestoreBackup;
        Heading.Text=completed!=null?(removing?TextOf("已保留资料并移出程序"):TextOf("已安装拾景")):
            Busy?TextOf("正在逐项核对…"):pending?TextOf("请确认本次操作"):removing?TextOf("卸载此版本"):TextOf("安装到新的独立目录");
        Explanation.Text=removing?TextOf("只处理此版本安装清单中未被改动的程序文件。资料、备份和额外文件保留在原处。"):
            TextOf("不替换旧版本，不需要管理员权限。应用只读链接素材，不会安装插件或切换正式资料。");
        DestinationLabel.Text=removing?TextOf("选择本版本安装文件夹的上一级目录"):TextOf("选择安装位置");
        FinalPath.Text=(removing?TextOf("将核对此处的安装凭据    "):TextOf("将创建    "))+path;
        Space.Text="";
        var preview=pending||completed!=null||Busy;
        if(!removing && !preview)
        {
            try
            {
                var drive=new DriveInfo(Path.GetPathRoot(path)!);
                Space.Text=(full?Phrase($"程序与随附组件预留 4.5 GiB    可用 {drive.AvailableFreeSpace/1073741824d:N1} GiB"):
                    Phrase($"基础程序预留 512 MiB    可用 {drive.AvailableFreeSpace/1073741824d:N1} GiB"))+
                    (upgrade?TextOf("    资料副本另计"):TextOf("    首次打开时选择资料位置"));
            }
            catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
            {Space.Text=TextOf("请核对目标磁盘与可用空间。");}
        }
        SourceNote.Text=Kind switch{
            InstallationTask.CopyLibrary=>TextOf("选择已关闭的完整 LibraryData 文件夹，保留日志文件。仅在新位置操作副本。"),
            InstallationTask.RestoreBackup=>TextOf("请选择 Backups 下带 NativeBackup.proof 的备份目录。限原 Windows 账户。旧备份无凭据时请改选已关闭的完整 LibraryData。"),
            _=>full?TextOf("首次启动时选择资料位置。同意后将自动安装检索与识图组件，约 3.75 GiB。原资料保持不变。"):TextOf("首次启动时选择新资料位置。旧版及其资料保持不变。")
        };
        PickSource.Visibility=ShowIf(upgrade);
        Migration.Visibility=ShowIf(!removing);
        Shortcut.Visibility=ShowIf(!removing && model.SupportsMenu);
        Options.Visibility=ShowIf(!preview);
        Outcome.Visibility=ShowIf(preview);
        NextSteps.Visibility=ShowIf(preview && !Busy);
        Guidance.Text=removing?TextOf("保留资料库、备份和额外文件。需要重新安装时请选择新位置。"):
            TextOf("旧程序和原资料保持独立。回退时关闭本版，再从旧目录启动。不要让旧程序打开新版资料。");
        if(completed!=null && !removing)Explanation.Text=TextOf("已核验离线文件清单和本机安装凭据。无需安装额外运行时。");
        Summary.Text=completed is null?path+(upgrade?TextOf("\n复制来源    ")+SourceBox.Text:""):
            Phrase($"{completed.ProgramDirectory}\n已核对 {completed.Verified:N0} 个程序与清单文件。")+
            (removing?TextOf("\n程序已移至该目录下以 Retained- 开头的保留区。保留区仍会占用磁盘空间。"):Phrase($"\n从 Try 文件夹打开 {"Shijing.Wpf.exe"}。"));
        if(completed?.PreferencesSkipped==true)
            Summary.Text+="\n"+TextOf("资料已复制。旧设置无法核实，首次打开时请重新选择检索模式和自动建库。");
        if(model.Menu==MenuOutcome.Added)Summary.Text+="\n"+TextOf("已添加到开始菜单。");
        if(model.Menu==MenuOutcome.Retired)Summary.Text+="\n"+TextOf("已移出本次安装的开始菜单入口。");
        if(model.Menu==MenuOutcome.CheckManually)Summary.Text+="\n"+TextOf("程序操作已完成。请手动核对开始菜单，未覆盖已有快捷方式。");
        Install.IsEnabled=Remove.IsEnabled=!Busy&&!pending&&completed==null;
        Install.Foreground=FindResource(removing?"Ink":"Accent") as System.Windows.Media.Brush;
        Remove.Foreground=FindResource(removing?"Accent":"Ink") as System.Windows.Media.Brush;
        Quit.IsEnabled=!Busy;
        BrowseInstall.Visibility=ShowIf(completed is {Removed:false});
        Reset.Visibility=ShowIf(pending);
        Progress.Visibility=ShowIf(Busy);
        Proceed.IsEnabled=!Busy && (completed!=null || !upgrade || SourceBox.Text.Length>0);
        Proceed.Visibility=ShowIf(completed==null||!removing);
        Proceed.Content=completed!=null?TextOf("打开拾景"):pending?removing?TextOf("确认卸载并保留资料"):TextOf("确认安装"):removing?TextOf("核对卸载位置"):TextOf("核对安装内容");
        Info.Text=Busy?TextOf("请等待本次文件核验完成。"):model.Error??(completed!=null?TextOf("请保留原始安装包和升级前的资料。"):
            removing?TextOf("请先关闭拾景。卸载不会删除你的方案或原始素材。"):
            TextOf("请从可信位置运行安装包。安装前建议备份旧版资料。"));
    }
    void SourceChoice(object sender,RoutedEventArgs e)
    {
        if(!IsInitialized || SourceBox==null)return;
        SourceBox.Clear();model.Reset();Update();
    }
    void InstallClick(object sender,RoutedEventArgs e){removing=false;model.Reset();Update();}
    void RemoveClick(object sender,RoutedEventArgs e){removing=true;model.Reset();Update();}
    void ResetClick(object sender,RoutedEventArgs e){model.Reset();Update();}
    void CloseClick(object sender,RoutedEventArgs e)=>Close();
    void BrowseClick(object sender,RoutedEventArgs e)
    {
        if(Result is not {Removed:false} installed)return;
        var folder=Path.Combine(installed.ProgramDirectory,"Try");
        try
        {
            if(!Directory.Exists(folder) || new DirectoryInfo(folder).LinkTarget!=null)throw new IOException();
            using var explorer=Process.Start(new ProcessStartInfo(folder){UseShellExecute=true});
        }
        catch(Exception){Info.Text=TextOf("请在文件资源管理器中打开上方显示的安装位置。");}
    }
    void ParentClick(object sender,RoutedEventArgs e)
    {
        var d=new OpenFolderDialog{Title=removing?TextOf("选择安装目录的上一级目录"):TextOf("选择安装位置"),Multiselect=false,AddToRecent=false};
        if(d.ShowDialog(this)==true)
        {
            var value=new DirectoryInfo(d.FolderName);
            DirectoryBox.Text=removing && value.Name=="拾景-"+model.Version && value.Parent!=null?
                value.Parent.FullName:d.FolderName;
            model.Reset();Update();
        }
    }
    void SourceClick(object sender,RoutedEventArgs e)
    {
        var d=new OpenFolderDialog{Title=Earlier.IsChecked==true?TextOf("选择已退出的原生版 LibraryData"):TextOf("选择本机核验备份"),Multiselect=false,AddToRecent=false};
        if(d.ShowDialog(this)==true)SourceSelected(d.FolderName);
    }
    public void SourceSelected(string path)
    {
        SourceBox.Text=path;model.Reset();Update();
    }
    async void ProceedClick(object sender,RoutedEventArgs e)
    {
        if(Busy)return;
        if(Result is {Removed:false} current)
        {
            try{
                var app=Path.Combine(current.ProgramDirectory,"Try","Shijing.Wpf.exe");
                using var instance=Process.Start(new ProcessStartInfo(app){WorkingDirectory=Path.GetDirectoryName(app)!,UseShellExecute=false});
                Close();
            }
            catch(Exception){Info.Text=TextOf("请从安装目录的 Try 文件夹手动打开拾景。");}
            return;
        }
        var request=new InstallationRequest(Kind,DirectoryBox.Text,Kind is InstallationTask.CopyLibrary or InstallationTask.RestoreBackup?SourceBox.Text:null);
        if(!Awaiting){model.Review(request);Update();return;}
        var task=model.ApplyAsync(request,Shortcut.IsChecked==true);Update();await task;Update();
    }
}
