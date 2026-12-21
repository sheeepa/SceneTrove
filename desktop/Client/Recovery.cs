using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;

namespace Shijing.Client;

public sealed record CopyResult(int Previous,int Current,ulong Frames,ulong Files,ulong Scenes);

public sealed partial class CoreHost
{
    static async Task VerifyImage(FileStream image,CancellationToken ct)
    {
        var digest=typeof(CoreHost).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(a=>a.Key=="NativeCoreSha256")?.Value;
        if (digest!=null && !Convert.ToHexString(await SHA256.HashDataAsync(image,ct))
            .Equals(digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException(TextOf("核心校验失败"));
    }
    public static async Task<CopyResult> BringForwardAsync(string target,string source,bool backup)
    {
        foreach(var path in new[]{target,source})
        {
            if(!Path.IsPathFullyQualified(path) || !Path.GetPathRoot(path)!.EndsWith(":\\") ||
               path.Any(char.IsControl))throw new IOException(TextOf("只接受本机资料目录。"));
            for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
                if(!dir.Exists || dir.LinkTarget!=null || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException(TextOf("请核对实际资料目录。"));
        }
        var exe=Path.Combine(target,"shijing-core.exe");
        if(new DirectoryInfo(target).Name!="Try" || new FileInfo(exe).LinkTarget!=null ||
            Path.Exists(Path.Combine(target,"LibraryData")))throw new IOException(TextOf("目标必须是首次使用的版本。"));
        var store=Path.Combine(source,"NativeLibrary","library.sqlite");
        var size=new FileInfo(store).Length;
        var wal=new FileInfo(store+"-wal");
        if(new DriveInfo(Path.GetPathRoot(target)!).AvailableFreeSpace < checked(size*2+(wal.Exists?wal.Length:0)+128L*1024*1024))
            throw new IOException(TextOf("可用空间不足。请保留旧版资料。"));
        await using var image=new FileStream(exe,FileMode.Open,FileAccess.Read,FileShare.Read,
            65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
        await VerifyImage(image,CancellationToken.None);
        var info=new ProcessStartInfo(exe)
        {
            WorkingDirectory=target,CreateNoWindow=true,UseShellExecute=false,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardInputEncoding=new System.Text.UTF8Encoding(false)
        };
        info.ArgumentList.Add("--recover-library");
        using var worker=Process.Start(info)??throw new IOException(TextOf("无法启动恢复核验。"));
        worker.BeginErrorReadLine();
        await worker.StandardInput.WriteLineAsync(backup?"backup":"closed");
        await worker.StandardInput.WriteLineAsync(source);
        worker.StandardInput.Close();
        var answer=await worker.StandardOutput.ReadLineAsync();
        await worker.WaitForExitAsync();
        if(worker.ExitCode!=0 || answer?.Split(' ') is not ["OK",var old,var now,var n,var files,var scenes] ||
            !File.Exists(Path.Combine(target,"LibraryData","Recovery.checked")))
            throw new IOException(TextOf("无法验证副本。请确认原生旧版已关闭、资料完整，或使用同账户的核验备份。"));
        return new(int.Parse(old),int.Parse(now),ulong.Parse(n),ulong.Parse(files),ulong.Parse(scenes));
    }
}
