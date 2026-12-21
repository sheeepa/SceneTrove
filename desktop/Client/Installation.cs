using Shijing.Contracts;
using System.Diagnostics;
using System.Security.Cryptography;
namespace Shijing.Client;

public sealed partial class CoreHost
{
    // A pending setup or the retained payload is never a fresh portable installation.
    public static FileStream? OpenInstalledSession()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory).Parent;
        if(directory==null)return null;
        bool Has(string name)=>Path.Exists(Path.Combine(directory.FullName,name));
        bool receipt=Has("Shijing.install");
        if(Has("Shijing.retiring") || Has("Shijing.retired") ||
           (Has("Shijing.preparing") && (!receipt || directory.Name.StartsWith("ShijingPending-",StringComparison.OrdinalIgnoreCase))) ||
           (directory.Name.StartsWith("Retained-",StringComparison.OrdinalIgnoreCase) && directory.Parent is {} parent &&
            (Path.Exists(Path.Combine(parent.FullName,"Shijing.retiring")) || Path.Exists(Path.Combine(parent.FullName,"Shijing.retired")))))
            throw new InvalidDataException(TextOf("此版本未安装完成或已移出。"));
        return receipt?new FileStream(Path.Combine(directory.FullName,"SHA256SUMS.txt"),FileMode.Open,FileAccess.Read,FileShare.Read):null;
    }

    public sealed class Maintenance : IInstallation
    {
        readonly string root;
        readonly string seal;
        readonly string? settings;
        public string Version{get;}
        public Maintenance(string folder,string hash,string? settings=null)
        {
            this.settings=settings;
            root=Path.GetFullPath(folder);
            seal=hash;
            LocalFolder(root);
            if(seal.Length!=64 || !seal.All(Uri.IsHexDigit))throw new InvalidDataException();
            using var data=File.OpenRead(Path.Combine(root,"SHA256SUMS.txt"));
            if(data.Length>1024*1024 || !Convert.ToHexString(SHA256.HashData(data)).Equals(hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(TextOf("程序清单无法核对"));
            Version=File.ReadAllText(Path.Combine(root,"VERSION")).Trim();
            if(Version.Length>64 || !Version.All(c=>char.IsAsciiLetterOrDigit(c) || c is '.' or '-'))
                throw new InvalidDataException(TextOf("版本号异常"));
        }
        static void LocalFolder(string target)
        {
            if(!Path.IsPathFullyQualified(target) || !Path.GetPathRoot(target)!.EndsWith(":\\") || target.Any(char.IsControl))
                throw new IOException(TextOf("请选择本机目录。"));
            for(var p=new DirectoryInfo(target);p!=null;p=p.Parent)
                if(!p.Exists || p.LinkTarget!=null || p.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException(TextOf("请选择现有的真实目录。"));
        }
        public async Task<InstallationResult> ApplyAsync(InstallationRequest request)
        {
            LocalFolder(request.Parent);
            string dest=Path.Combine(request.Parent,"拾景-"+Version);
            var remove=request.Task==InstallationTask.Remove;
            var verb=request.Task switch {
                InstallationTask.New=>"install",InstallationTask.Remove=>"retire-confirmed",
                InstallationTask.CopyLibrary=>"closed",InstallationTask.RestoreBackup=>"backup",
                _=>throw new InvalidOperationException()
            };
            if(remove)LocalFolder(dest);
            else if(Path.Exists(dest))throw new IOException(TextOf("同名目录已存在。请选择其他位置，旧版不会被替换。"));
            var need=Version=="1.0.0-beta.12"?4608L*1024*1024:512L*1024*1024;
            if(request.Task is InstallationTask.CopyLibrary or InstallationTask.RestoreBackup)
            {
                var from=request.Source??throw new IOException(TextOf("请选择原生资料或备份。"));
                LocalFolder(from);
                var prefix=Path.TrimEndingDirectorySeparator(Path.GetFullPath(from));
                for(var at=new DirectoryInfo(request.Parent);at!=null;at=at.Parent)
                    if(string.Equals(Path.TrimEndingDirectorySeparator(at.FullName),prefix,StringComparison.OrdinalIgnoreCase))
                        throw new IOException(TextOf("安装位置位于要复制的资料目录内，请改选其他位置。"));
                var db=Path.Combine(from,"NativeLibrary","library.sqlite");
                var wal=new FileInfo(db+"-wal");
                need=checked(need+2*new FileInfo(db).Length+(wal.Exists?wal.Length:0));
            }
            if(!remove && new DriveInfo(Path.GetPathRoot(dest)!).AvailableFreeSpace<need)
                throw new IOException(TextOf("可用空间不足，请为资料副本留出足够空间。"));
            var bin=Path.Combine(root,"Try");
            LocalFolder(bin);
            var path=Path.Combine(bin,"shijing-core.exe");
            if(new FileInfo(path).LinkTarget!=null)throw new IOException(TextOf("程序路径不可用。"));
            await using var image=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous);
            await VerifyImage(image,CancellationToken.None);
            var info=new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=bin,CreateNoWindow=true,
                RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=true,
                StandardInputEncoding=new System.Text.UTF8Encoding(false)};
            info.ArgumentList.Add("--maintain-image");
            using var task=Process.Start(info)??throw new IOException(TextOf("本机维护程序未启动。"));
            task.BeginErrorReadLine();
            await task.StandardInput.WriteLineAsync(seal.ToLowerInvariant());
            await task.StandardInput.WriteLineAsync(verb);
            await task.StandardInput.WriteLineAsync(remove?dest:request.Parent);
            if(!remove && request.Source!=null)await task.StandardInput.WriteLineAsync(request.Source);
            task.StandardInput.Close();
            var response=await task.StandardOutput.ReadLineAsync();
            await task.WaitForExitAsync();
            if(task.ExitCode!=0 || response?.Split(' ') is not ["OK",var n] || !int.TryParse(n,out int count))
                throw new IOException(remove?TextOf("未完成卸载。请关闭使用中的程序，核对文件和安装凭据，保留现有目录。"):
                    TextOf("未完成安装。请检查清单、目录权限、旧资料是否已退出或备份凭据是否匹配。"));
            if(!remove && !File.Exists(Path.Combine(dest,"Shijing.install")))
                throw new IOException(TextOf("安装凭据尚未完成，请保留现有目录。"));
            bool issue=false;
            if(!remove && request.Task==InstallationTask.CopyLibrary && request.Source!=null && settings!=null)
            {
                try{SmartPreferences.ImportDisplay(settings,request.Source,Path.Combine(dest,"Try"));}
                catch(Exception){issue=true;}
            }
            return new(dest,count,remove,issue);
        }
    }
}
