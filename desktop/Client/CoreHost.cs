using System.Diagnostics;
using System.Security.Cryptography;
using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class CoreHost(string directory, string mode, LibraryChoice? choice=null) : IBrowse, IDirectories, IPositions, IAsyncDisposable
{
    readonly string profile = Profile(directory,mode,choice);
    static string Profile(string directory, string mode,LibraryChoice? choice)
    {
        if (!Path.IsPathFullyQualified(directory) || !Path.GetPathRoot(directory)!.EndsWith(":\\"))
            throw new IOException();
        for(var p = new DirectoryInfo(directory); p != null; p=p.Parent)
            if (p.LinkTarget!=null || (p.Exists && p.Attributes.HasFlag(FileAttributes.ReparsePoint))) throw new IOException();
        if(choice!=null && (mode!="local" || choice.Folder!=directory ||
            (choice.ExistingId==null ? Path.Exists(directory) : !Directory.Exists(directory))))
            throw new IOException(TextOf("资料位置已发生变化，请重新选择。"));
        if(mode=="local" && LibraryHomes.Older(directory))
            throw new IOException(TextOf("请打开本版创建的资料库。旧资料请通过安装器复制。"));
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint)!=0) throw new IOException();
        var marker = Path.Combine(directory,mode=="local"?"NativeLibrary.id":"NativeTrial.id");
        if (File.Exists(marker))
        {
            var fileInfo = new FileInfo(marker);
            if(mode=="local" && !File.Exists(Path.Combine(directory,"NativeLibrary","library.sqlite")))
                throw new IOException(TextOf("资料不完整，请保留目录并核对备份"));
            if (fileInfo.LinkTarget != null || fileInfo.Length!=32) throw new IOException();
            var existing=Guid.ParseExact(File.ReadAllText(marker),"N").ToString("N");
            if(choice!=null && existing!=choice.ExistingId)throw new IOException(TextOf("所选资料身份已改变。"));
            return existing;
        }
        if(choice?.ExistingId!=null)throw new IOException(TextOf("所选资料标记已丢失。"));
        if (Directory.EnumerateFileSystemEntries(directory).Any())
            throw new IOException(TextOf("目录已有其他资料，未接管"));
        var value = Guid.NewGuid().ToString("N");
        using var file = File.Open(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        file.Write(System.Text.Encoding.ASCII.GetBytes(value));
        return value;
    }
    readonly SemaphoreSlim gate = new(1);
    Process? child;
    CoreClient? channel;
    bool disposed;
    public Action<string,double,double,double,double>? Timed {get;set;}
    public bool Running => child is { HasExited: false };
    CoreClient Client => Running && channel != null ? channel : throw new IOException(TextOf("核心已停止"));

    public async Task<Session> ConnectAsync(CancellationToken cancellation)
    {
        await gate.WaitAsync(cancellation);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (Running) return await Client.ConnectAsync(cancellation);
            await CloseChannelAsync();
            var executable = Path.Combine(AppContext.BaseDirectory, "shijing-core.exe");
            if (new FileInfo(executable).LinkTarget != null) throw new IOException(TextOf("核心路径不可用"));
            await using var image = new FileStream(executable,FileMode.Open,FileAccess.Read,FileShare.Read,
                65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
            await VerifyImage(image,cancellation);
            var instance = Guid.NewGuid().ToString("N");
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var home = Directory.CreateDirectory(Path.Combine(directory, mode=="local"?"NativeLibrary":"NativeTrial"));
            if (home.LinkTarget != null) throw new IOException(TextOf("资料位置不可用"));
            var info = new ProcessStartInfo(executable)
            {
                WorkingDirectory = home.FullName, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardInput = true, RedirectStandardError = true,
                StandardInputEncoding = new System.Text.UTF8Encoding(false)
            };
            child = Process.Start(info) ?? throw new IOException(TextOf("无法启动本机核心"));
            try
            {
                // Consume stderr asynchronously. Child diagnostics may contain private data.
                child.BeginErrorReadLine();
                var route=mode=="local" && providers is {} grant?ProviderRoute(grant):mode;
                await child.StandardInput.WriteLineAsync($"{profile} {instance} {key} {route}");
                var line = await child.StandardOutput.ReadLineAsync(cancellation).AsTask()
                    .WaitAsync(TimeSpan.FromSeconds(12), cancellation);
                if (!int.TryParse(line, out int port) || port is < 1 or > 65535 || !Running)
                    throw new IOException(TextOf("核心未就绪"));
                channel = new CoreClient(port, profile, instance, key){Timed=Timed};
                var session = await Client.ConnectAsync(cancellation);
                if (session.Build != "1.0.0" || !session.Capabilities.Contains("randomPage") ||
                    !session.Capabilities.Contains(mode=="local"?"localLibrary":"syntheticReview"))
                    throw new InvalidDataException(TextOf("本机核心版本不匹配"));
                return session;
            }
            catch { await CloseChannelAsync(); throw; }
        }
        finally { gate.Release(); }
    }

    public async Task FixtureAsync(string action)
    {
        if (mode != "hundred" || action is not ("insert" or "hide" or "stop") || !Running)
            throw new InvalidOperationException();
        await child!.StandardInput.WriteLineAsync(action);
        if (action == "stop") await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
    }

    async Task CloseChannelAsync()
    {
        channel?.Dispose();
        channel = null;
        if (child == null) return;
        if (!child.HasExited)
        {
            child.StandardInput.Close();
            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        child.Dispose();
        child = null;
    }
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try { disposed = true; await CloseChannelAsync(); }
        finally { gate.Release(); }
    }
    public Task<CoreState> StateAsync(CancellationToken ct) => Client.StateAsync(ct);
    public Task<EventBatch> EventsAsync(string after, CancellationToken ct) => Client.EventsAsync(after, ct);
    public Task<Page> OpenAsync(Search search, CancellationToken ct) => Client.OpenAsync(search, ct);
    public Task<DirectoryPage> FoldersAsync(string? sourceId,string? folder,bool objectsOnly,CancellationToken ct) =>
        Client.FoldersAsync(sourceId,folder,objectsOnly,ct);
    public Task<ItemPosition> LocateAsync(string listId,string assetId,CancellationToken ct) =>
        Client.LocateAsync(listId,assetId,ct);
    public Task<Page> PageAsync(string list, int start, CancellationToken ct) => Client.PageAsync(list, start, ct);
    public Task<Detail> DetailAsync(string id, CancellationToken ct) => Client.DetailAsync(id, ct);
}
