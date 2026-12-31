using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

internal readonly record struct Identity(string Value, long Length, long Modified, uint Links, ulong Volume,long Changes=0);

internal static class FileIdentity
{
    [StructLayout(LayoutKind.Sequential)]
    struct Information
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Access, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicInfo { public long Created, Accessed, Written, Changed; public uint Attributes; }
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle,int infoClass,out BasicInfo info,uint length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string file, uint access, uint share, IntPtr security, uint creation,
        uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, out Information data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder value, uint size, uint flags);
    [DllImport("libc", EntryPoint="open", SetLastError = true)]
    static extern int OpenUnix(string path, int flags);
    [DllImport("libc", EntryPoint="fstat", SetLastError = true)]
    static extern int UnixStat(SafeFileHandle fd, [Out] byte[] buffer);

    // Win32 needs the extended local name on machines where the OS path policy is disabled.
    // Apply it only after canonicalization, never to UNC, device or caller-provided raw prefixes.
    internal static string Win32Path(string path)
    {
        if(path.Length<240)return path;
        if(!Windows || !char.IsAsciiLetter(path[0]) || path[1]!=':' || path[2]!='\\' ||
           path!=Path.GetFullPath(path) || !ArchiveFiles.Key(path[3..].Replace('\\','/')))
            throw new ReadFailure("unsafe_path");
        return @"\\?\"+path;
    }

    public static void Create(string path)
    {
        if (Path.Exists(path) || new DirectoryInfo(path).LinkTarget!=null)
            throw new ReadFailure("conflict");
        if (OperatingSystem.IsWindows())
        {
            if (!CreateDirectoryW(Win32Path(path),IntPtr.Zero)) throw new IOException("directory_unavailable");
        }
        else if (MakeDirectory(path,448)!=0) throw new IOException("directory_unavailable");
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool CreateDirectoryW(string name,IntPtr security);
    [System.Runtime.InteropServices.DllImport("libc",EntryPoint="mkdir")]
    static extern int MakeDirectory(string name,int mode);

    public static bool Windows => OperatingSystem.IsWindows();
    public static StringComparison Compare => Windows || OperatingSystem.IsMacOS()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    public static string Plain(string path, bool allowMissing = false)
    {
        if (!Path.IsPathFullyQualified(path) || path.Any(char.IsControl) || path.StartsWith(@"\\") ||
            Windows && (path.AsSpan(2).Contains(':') || !char.IsAsciiLetter(path[0]) || path[1] != ':'))
            throw new ReadFailure("unsafe_path");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (Windows && new DriveInfo(Path.GetPathRoot(full)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new ReadFailure("unsupported_volume");
        for (var d = new DirectoryInfo(full); d != null; d = d.Parent)
        {
            if (d.LinkTarget != null || (d.Exists && (d.Attributes & (FileAttributes.ReparsePoint |
                FileAttributes.Offline)) != 0)) throw new ReadFailure("unsafe_path");
        }
        if (!allowMissing && !Directory.Exists(full)) throw new DirectoryNotFoundException();
        return full;
    }

    public static SafeFileHandle DirectoryHandle(string path)
    {
        if (Windows)
        {
            var handle = CreateFileW(Win32Path(Path.GetFullPath(path)), 0x80, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            if (!handle.IsInvalid) return handle;
            handle.Dispose();
            throw new IOException("directory_unavailable");
        }
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        int fd = OpenUnix(path, OperatingSystem.IsMacOS() ? 0x1000000 | 0x100000 | 0x100 : 0x80000 | 0x10000 | 0x20000);
        if (fd < 0) throw new IOException("directory_unavailable");
        return new SafeFileHandle(new IntPtr(fd), true);
    }

    public static Identity Inspect(SafeFileHandle handle, string expected, bool directory)
    {
        if (!Windows) return UnixIdentity(handle, directory);
        if (!GetFileInformationByHandle(handle, out var data) ||
            (data.Attributes & (0x400 | 0x1000 | 0x40000 | 0x400000)) != 0 ||
            ((data.Attributes & 16) != 0) != directory || !directory && data.Links != 1)
            throw new ReadFailure("unsafe_file");
        if(!GetFileInformationByHandleEx(handle,0,out var basic,(uint)Marshal.SizeOf<BasicInfo>()))
            throw new ReadFailure("unsafe_file");
        var name = new StringBuilder(512);
        var length = GetFinalPathNameByHandleW(handle, name, (uint)name.Capacity, 0);
        if (length >= name.Capacity && length <= 32768)
        {
            name.EnsureCapacity((int)length + 1);
            length = GetFinalPathNameByHandleW(handle, name, (uint)name.Capacity, 0);
        }
        if (length < 5 || length >= name.Capacity || !name.ToString().StartsWith(@"\\?\") ||
            !string.Equals(Path.TrimEndingDirectorySeparator(name.ToString()[4..]),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(expected)), StringComparison.OrdinalIgnoreCase))
            throw new ReadFailure("unsafe_path");
        return new($"{data.Volume:X8}-{data.IndexHigh:X8}{data.IndexLow:X8}-{data.Created.dwHighDateTime:X8}{data.Created.dwLowDateTime:X8}",
            ((long)data.SizeHigh << 32) | data.SizeLow, ((long)data.Written.dwHighDateTime << 32) |
            (uint)data.Written.dwLowDateTime, data.Links, data.Volume,basic.Changed);
    }

    static Identity UnixIdentity(SafeFileHandle handle, bool directory)
    {
        bool darwin = OperatingSystem.IsMacOS();
        if (!darwin && (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64))
            throw new PlatformNotSupportedException();
        // Darwin 64-bit and glibc x86-64 have different struct stat layouts.
        var bytes = new byte[512];
        if (UnixStat(handle, bytes) != 0) throw new IOException("identity_unavailable");
        var mode = BitConverter.ToUInt16(bytes, darwin ? 4 : 24);
        ulong links = darwin ? BitConverter.ToUInt16(bytes, 6) : BitConverter.ToUInt64(bytes, 16);
        if ((mode & 0xf000) != (directory ? 0x4000 : 0x8000) || !directory && links != 1)
            throw new ReadFailure("unsafe_file");
        var volume = darwin ? BitConverter.ToUInt32(bytes, 0) : BitConverter.ToUInt64(bytes, 0);
        var index = BitConverter.ToUInt64(bytes, 8);
        long modified = unchecked(BitConverter.ToInt64(bytes, darwin ? 48 : 88) * 1_000_000_000 +
            BitConverter.ToInt64(bytes, darwin ? 56 : 96));
        return new($"{volume:X}-{index:X}", BitConverter.ToInt64(bytes, darwin ? 96 : 48),
            modified, (uint)links, volume);
    }
}
