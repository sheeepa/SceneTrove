using System.Globalization;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using SceneTrove.ApplicationContracts;
using SceneTrove.Client;
using SceneTrove.StudioHost;
using SceneTrove.Adapters.Platform;
using System.Reflection;
using SceneTrove.Contracts;
using SceneTrove.Host;
using SceneTrove.Kernel;
using SceneTrove.Presentation;
using SceneTrove.Presentation.Shell;
using SkiaSharp;

namespace SceneTrove.Studio;

public sealed partial class StudioApp : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (desktop.Args is ["--self-check"])
            {
                desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => VerifyAsync(desktop));
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var edition=Edition;
            WindowsLayout layout;
            try
            {
                layout=WindowsLayout.Open(AppContext.BaseDirectory,
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),edition,
                    desktop.Args is ["--portable"]);
            }
            catch(Exception ex) when(ex is IOException or ReadFailure or UnauthorizedAccessException or ArgumentException)
            {
                desktop.MainWindow=new Avalonia.Controls.Window
                {
                    Title="拾景 SceneTrove",Width=550,Height=215,Content=new Avalonia.Controls.Border
                    {
                        Padding=new Thickness(24),Child=Dialogs.Text(
                            "无法打开数据位置。请检查解压目录、便携标记以及当前用户的写入权限，保留原有资料库。\n\n"+
                            "Cannot open the data location. Check the extracted folder, portable marker and write access. Keep existing libraries in place.")
                    }
                };
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var account=layout.Account;
            var settings=layout.Settings;
            Language.Set(LanguageSettings.Read(settings));
            var homes=layout.Homes;
            var start = new LibraryStart(homes);
            desktop.MainWindow = new LibraryWindow(start, async choice =>
            {
                var session = await StudioSession.OpenAsync(choice, account,()=>Dialogs.AskAsync(desktop.MainWindow!,
                    Language.Say("备份并升级资料库","Back up and upgrade this library"),
                    choice.Folder+"\n\n"+Language.Say(
                        "将先在库内 Backups 保存并核验旧版快照，再升级整理记录。旧版无法打开升级后的库。回退时请用旧版恢复升级前的备份。原件不变。",
                        "A verified copy in Backups is required before upgrading metadata. Older builds cannot open the upgraded library. To roll back, restore the previous snapshot in the old build. Originals stay in place."),
                    Language.Say("备份并升级","Back up and upgrade")),layout);
                try
                {
                    start.Register(session.Model.LibraryId);
                    var window = new StudioWindow(session.Model, english => LanguageSettings.Write(settings, english)){Layout=layout};
                    window.StopSession = session.DisposeAsync;
                    desktop.MainWindow = window;
                    window.Show();
                }
                catch { await session.DisposeAsync(); throw; }
            },account);
        }
        base.OnFrameworkInitializationCompleted();
    }

    public static string Edition
    {
        get
        {
            var assembly=typeof(StudioApp).Assembly;
            var label=assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion.Split('+')[0]??"local";
            return WindowsLayout.Stable(label) && !assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .Any(a=>a.Key=="DistributionChannel" && a.Value=="stable") ? label+"-dev" : label;
        }
    }

    static async void VerifyAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        int status = 1;
        try
        {
            var root = Directory.CreateTempSubdirectory("SceneTroveStudio-").FullName;
            // Exercise the actual package marker and isolate all test state, even on a previously used machine.
            var portable=WindowsLayout.PortablePackage(AppContext.BaseDirectory);
            if(WindowsLayout.Stable(Edition) || Edition.StartsWith("1.0.0-rc.",StringComparison.Ordinal))_ = SessionTray.LoadMark();
            var app=Directory.CreateDirectory(Path.Combine(root,"App")).FullName;
            if(portable)await File.WriteAllTextAsync(Path.Combine(root,"Portable.json"),WindowsLayout.PortableMarker);
            var layout=WindowsLayout.Open(app,root,Edition);
            int checkedFiles=await (layout with {Program=Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)})
                .CheckPayloadAsync(default);
            var choice=layout.Homes.Suggest(layout.DefaultRoot);
            await using (var session = await StudioSession.OpenAsync(choice,layout.Account,layout:layout))
            {
                var window = new StudioWindow(session.Model, _ => false, false)
                {
                    ShowActivated = false, ShowInTaskbar = false, Position = new PixelPoint(-30000,-30000),
                    WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.Manual
                };
                desktop.MainWindow = window;
                window.Show();
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => window.UpdateLayout(),
                    Avalonia.Threading.DispatcherPriority.Background);
                if (window.Bounds.Width < 500 || !session.Model.Empty ||
                    (await session.Model.Access.StatusAsync(default)).Enabled) throw new InvalidDataException();
                layout.Homes.Remember(choice,session.Model.LibraryId);
                if(layout.Homes.Current()?.ExistingId!=session.Model.LibraryId || layout.Portable!=portable ||
                    Directory.EnumerateFileSystemEntries(app).Any())throw new InvalidDataException();
                window.Close();
            }
            await File.WriteAllTextAsync(Path.Combine(root,"layout.json"),System.Text.Json.JsonSerializer.Serialize(new
            {
                version=Edition,portable,checkedFiles,appChanged=false,externalAccess=false,
                data=Path.GetRelativePath(root,layout.DefaultRoot).Replace('\\','/')
            }));
            status = 0;
        }
        catch (Exception) { status = 1; }
        desktop.Shutdown(status);
    }
}

public sealed class StudioSession : IAsyncDisposable
{
    readonly ManagedSession session;
    public StudioShell Model { get; }
    StudioSession(ManagedSession session, StudioShell model) => (this.session, Model)=(session, model);

    public static string WorkerPath => Path.Combine(AppContext.BaseDirectory,"SceneTrove.SceneWorker.exe");
    public static string WorkerDigest => SceneDigest;

    public static string SceneDigest => typeof(StudioApp).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .SingleOrDefault(a=>a.Key=="SceneWorkerDigest")?.Value ?? "";

    public static async Task<StudioSession> OpenAsync(LibraryChoice choice,string account,Func<Task<bool>>? approveUpgrade=null,
        WindowsLayout? layout=null)
    {
        var session=await ManagedSession.OpenAsync(choice, WorkerPath, WorkerDigest, new PngEncoder(), ContactSheet, default, account, SceneDigest,approveUpgrade,layout);
        StudioShell? shell=null;
        try
        {
            var workspace = new Workspace(session.Browser, reads: session.Reads, ports: session.Ports)
            {
                NumericChecks = NumericChecks.Create()
            };
            shell = new StudioShell(workspace, session.Access, session.LibraryId)
            {
                Models = session.Models, Viewer = session.Viewer, Organization = session.Organization, Products=session.Products, Sheets=session.Sheets, Projects=session.Projects,
                Relations = session.Relations, Rights = session.Rights, Textures = session.Textures, Exchange = session.Exchange, Transfer = session.Transfer, Jobs = session.Jobs
            };
            await shell.StartAsync();
            return new(session, shell);
        }
        catch
        {
            shell?.Dispose();
            await session.DisposeAsync();
            throw;
        }
    }

    public static byte[] ContactSheet(byte[][] previews)
    {
        using var board=new SKBitmap(660,440);
        using var canvas=new SKCanvas(board);
        canvas.Clear(new SKColor(25,25,27));
        for(int i=0;i<Math.Min(3,previews.Length);++i)
        {
            using var picture=SKBitmap.Decode(previews[i]);
            if (picture==null) continue;
            using var image=SKImage.FromBitmap(picture);
            float side=previews.Length==2 ? 329 : i==0 ? 438 : 218;
            float scale=side/Math.Max(image.Width,image.Height);
            float x=previews.Length==2?i*331:i==0?0:442;
            float y=previews.Length==2?55:i==0?1:i==1?0:222;
            x+=(side-image.Width*scale)/2;
            y+=(side-image.Height*scale)/2;
            canvas.DrawImage(image,new SKRect(x,y,x+image.Width*scale,y+image.Height*scale),
                new SKSamplingOptions(SKFilterMode.Linear));
        }
        using var output=SKImage.FromBitmap(board);
        using var data=output.Encode(SKEncodedImageFormat.Png,100);
        return data.ToArray();
    }

    public async ValueTask DisposeAsync()
    {
        await Model.FinishWorkAsync();
        Model.Dispose();
        await session.DisposeAsync();
    }
}

public static class Language
{
    public static void Set(bool english)
    {
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo(english ? "en-US" : "zh-CN");
        CultureInfo.CurrentUICulture = CultureInfo.DefaultThreadCurrentUICulture;
    }
    public static string Say(string zh, string en) => InterfaceText.IsEnglish ? en : zh;
}

public sealed class PngEncoder : IPreviewEncoder
{
    public byte[] Encode(byte[] png, int maxEdge, int maxBytes)
    {
        using var source = SKBitmap.Decode(png) ?? throw new ReadFailure("invalid_preview");
        double scale = Math.Min(1, (double)maxEdge / Math.Max(source.Width, source.Height));
        using var bitmap = new SKBitmap(Math.Max(1, (int)(scale * source.Width)), Math.Max(1, (int)(scale * source.Height)));
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        using var input = SKImage.FromBitmap(source);
        canvas.DrawImage(input, new SKRect(0, 0, bitmap.Width, bitmap.Height), new SKSamplingOptions(SKFilterMode.Linear));
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.Size <= maxBytes ? data.ToArray() : throw new ReadFailure("preview_too_large");
    }
}
