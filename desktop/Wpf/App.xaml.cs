using System.IO;
using System.Windows;
using Shijing.Client;
using Shijing.Presentation;
using Shijing.Contracts;

namespace Shijing.Wpf;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if(e.Args is [] or ["--maintain-image",_])
        {
            var user=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            LanguageSession.Apply(LanguageSettings.Read(user));
            LanguageSession.Save=english=>LanguageSettings.Write(user,english);
        }
        if(e.Args is ["--maintain-image" or "--check-installer",var hash])
        {
            var verify=e.Args[0]=="--check-installer";
            try
            {
                var root=Directory.GetParent(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar))!.FullName;
                var maintenance=new CoreHost.Maintenance(root,hash,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                var programs=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                var controller=new Installation(maintenance,
                    !verify && maintenance.Version.StartsWith("1.0.0-beta.15",StringComparison.Ordinal)?
                        new StartMenu(programs,"Shijing.Wpf.exe"):null);
                var pane=new MaintenanceWindow(controller,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                if(verify)
                {
                    pane.ShowActivated=false;pane.ShowInTaskbar=false;pane.WindowStartupLocation=WindowStartupLocation.Manual;
                    pane.Left=-16000;pane.Top=-16000;pane.Show();pane.UpdateLayout();pane.Close();
                }else pane.ShowDialog();
                Shutdown(0);
            }
            catch
            {
                if(!verify)MessageBox.Show(TextOf("安装内容无法核实，请保留原版资料并核对安装包。"),TextOf("拾景"));
                Shutdown(1);
            }
            return;
        }
        bool check = e.Args is ["--self-check"] or ["--check-channel"] or ["--check-library"];
        try
        {
#if SHIJING_PUBLIC_BETA
            if(e.Args is not ([] or ["--self-check"] or ["--check-library"])) { Shutdown(2);return; }
            await RunAsync(check,e.Args is ["--self-check"],false);
#else
            await RunAsync(check,e.Args is ["--self-check"],e.Args is ["--demo"] or ["--check-channel"] or ["--self-check"]);
#endif
            Shutdown(0);
        }
        catch
        {
            if (!check) MessageBox.Show(TextOf("无法打开独立本机资料。请先检查本版是否已在运行，或核对程序完整性、资料目录和可用空间。请保留原有资料。"), TextOf("拾景"));
            Shutdown(1);
        }
    }
    static async Task RunAsync(bool check,bool temporary,bool demo)
    {
        using var active=CoreHost.OpenInstalledSession();
        LibraryStart? start=null;
#if SHIJING_PUBLIC_BETA
        if(!check)
        {
            start=new LibraryStart(new LibraryHomes(AppContext.BaseDirectory,
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),active!=null));
            start.Initialize();
            if(!start.Automatic)
            {
                var pick=new FirstLibrary(start);
                pick.ShowDialog();
                if(!pick.Accepted)return;
            }
        }
#endif
        var dir = start?.Choice is {} selection ? new DirectoryInfo(selection.Folder) :
            temporary ? Directory.CreateTempSubdirectory("ShijingDemo-") :
            new DirectoryInfo(Path.Combine(AppContext.BaseDirectory,demo?"TrialData":"LibraryData"));
        if (dir.LinkTarget != null) throw new IOException();
        await using var core = new CoreHost(dir.FullName, demo?"rain":"local",start?.Choice);
        SmartEdition? intelligence=null;
#if SHIJING_SMART_EDITION
        if(start!=null)
        {
            var account=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            IPackDownloads? downloads=null;
            try {downloads=new PackDownloads(account,dir.FullName,DownloadCatalog.Current());}
            catch(Exception){/* An invalid supply map disables all network sources. Local packs remain usable. */}
            intelligence=new SmartEdition(new SmartPreferences(account,dir.FullName,core.ProfileId,AppContext.BaseDirectory),
                core,core,downloads);
            await intelligence.InitializeAsync(default);
        }
#endif
        using var model = new Workspace(core,intelligence);
        var window = new MainWindow(model);
        Current.MainWindow=window;
        using var closed = new CancellationTokenSource();
        window.Closed += (_, _) => closed.Cancel();
        if (check)
        {
            window.ShowInTaskbar = false;
            window.ShowActivated = false;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = window.Top = -16000;
        }
        var others = new List<Workspace>();
        void AnotherWindow()
        {
            var other = model.Companion();
            var companion = new MainWindow(other){ Owner=window };
            companion.Another+=AnotherWindow;
            others.Add(other);
            companion.Closed+=(_,_)=>{others.Remove(other);other.Dispose();};
            companion.Show();
            _=Synchronize(other);
        }
        async Task Synchronize(Workspace vm)
        {
            try
            {
                if(vm.ChangingProvider)return;
                if(vm.Online){await vm.PollAsync();await vm.AdvanceAutomaticAsync();}
                else await vm.ConnectAsync();
            }
            catch (Exception) { if (others.Contains(vm)) vm.Invalidate(); }
        }
        window.Another+=AnotherWindow;
        window.Show();
        await model.ConnectAsync();
        if(start!=null)
        {
            try {start.Register(core.ProfileId);}
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                model.Notify(TextOf("本次资料位置未能记住。请在「管理来源与备份」记下路径，下次手动打开。"));
            }
        }
        if(intelligence?.Ask==true && !closed.IsCancellationRequested)await window.OfferIntelligenceAsync();
        if(closed.IsCancellationRequested)return;
        if (!demo && !check && model.Sources.Any(s=>s.State=="active") && !model.Sources.Any(s=>s.CanContinue))
            await window.StartPacksAsync();
        if (check)
        {
            if (!demo)
            {
                if (!model.Local || model.Page==null) throw new InvalidDataException();
                window.Close();
                return;
            }
            if (model.Page?.Total != 12) throw new InvalidDataException();
            await window.LightsAsync();
            if (model.Page?.Total != 2 || model.Page.Unknown!=1) throw new InvalidDataException();
            window.Close();
            return;
        }
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(closed.Token))
            {
                try
                {
                    foreach(var other in others.ToArray()) await Synchronize(other);
                    if(model.ChangingProvider)continue;
                    if (model.Online)
                    {
                        await model.PollAsync();await model.AdvanceAutomaticAsync();
                        await window.CheckFolderChangesAsync();
                    }
                    else await model.ConnectAsync();
                }
                catch (Exception) when (!closed.IsCancellationRequested) { model.Invalidate(); }
            }
        }
        catch (OperationCanceledException) when (closed.IsCancellationRequested) { }
    }
}
