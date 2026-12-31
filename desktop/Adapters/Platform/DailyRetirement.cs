using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

// Only the application's own completed daily sets may rotate. No path-based recursive removal.
internal static class DailyRetirement
{
    static ReadFailure Hold()=>new("reconcile_required");

    internal static void Retire(string parent,string operation,string expectedId,IReadOnlyDictionary<string,string> files)
    {
        if (!OperatingSystem.IsWindows() || !Guid.TryParseExact(operation,"N",out _) ||
            Path.GetFileName(parent)!="Daily" || Path.GetFileName(Path.GetDirectoryName(parent))!="Backups" ||
            files.Count is <2 or >3 || !files.ContainsKey("studio.sqlite") || !files.ContainsKey("receipt.json") ||
            files.Keys.Any(k=>k is not ("studio.sqlite" or "receipt.json" or "MigrationSummary.json"))) throw Hold();
        using var root=new ArchiveFiles.Folder(parent);
        var path=FileIdentity.Plain(Path.Combine(root.Name,operation));
        using var directory=CreateFileW(path,0x10080,3,IntPtr.Zero,3,0x02200000,IntPtr.Zero);
        if (directory.IsInvalid || FileIdentity.Inspect(directory,path,true).Value!=expectedId) throw Hold();
        var held=new List<FileStream>();
        try
        {
            foreach(var (leaf,key) in files)
            {
                string file=Path.Combine(path,leaf);
                var guard=CreateFileW(file,0x80010080,0,IntPtr.Zero,3,0x00200000,IntPtr.Zero);
                FileStream stream;
                try { stream=new FileStream(guard,FileAccess.Read); }
                catch { guard.Dispose(); throw Hold(); }
                held.Add(stream);
                var id=FileIdentity.Inspect(guard,file,false);
                LegacyEvidence.SingleStream(guard);
                if (id.Value+":"+Convert.ToHexString(SHA256.HashData(stream))!=key) throw Hold();
            }
            if (!files.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(Directory.EnumerateFileSystemEntries(path)
                .Select(p=>Path.GetFileName(p)))) throw Hold();
            // A directory has no unnamed data stream. Refuse any extra named stream.
            using(var streams=FindFirstStreamW(path,0,new byte[1024],0))
                if(!streams.IsInvalid || Marshal.GetLastWin32Error()!=38) throw Hold();
            foreach(var stream in held) RetireHandle(stream.SafeFileHandle);
        }
        finally { foreach(var file in held) file.Dispose(); }
        if (Directory.EnumerateFileSystemEntries(path).Any()) throw Hold();
        RetireHandle(directory);
    }

    static void RetireHandle(SafeFileHandle file)
    {
        int disposition=1;
        if (!SetFileInformationByHandle(file,4,ref disposition,sizeof(int))) throw Hold();
    }

    sealed class StreamSearch : SafeHandleZeroOrMinusOneIsInvalid
    {
        public StreamSearch():base(true) { }
        protected override bool ReleaseHandle()=>FindClose(handle);
    }

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true, ExactSpelling=true)]
    static extern StreamSearch FindFirstStreamW(string name,int level,[Out] byte[] data,int flags);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool FindClose(IntPtr handle);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true, ExactSpelling=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle,int type,ref int data,uint bytes);
}
