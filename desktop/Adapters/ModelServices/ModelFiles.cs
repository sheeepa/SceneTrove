using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;
namespace SceneTrove.Adapters.Models;

internal static class ModelFiles
{
    internal const long Reserve = 80L << 30;

    public static string Check(string path, bool existing = true)
    {
        if (!Path.IsPathFullyQualified(path) || !Path.GetFullPath(path).Equals(path, StringComparison.Ordinal) ||
            OperatingSystem.IsWindows() && (Path.GetPathRoot(path) is not { Length: 3 } ||
                path.AsSpan(2).Contains(':') || new DriveInfo(Path.GetPathRoot(path)!).DriveType is not
                    (DriveType.Fixed or DriveType.Removable))) throw new ReadFailure("invalid_model_path");
        for (var info = new DirectoryInfo(path); info != null; info = info.Parent)
            if (info.LinkTarget != null || Path.Exists(info.FullName) &&
                File.GetAttributes(info.FullName).HasFlag(FileAttributes.ReparsePoint))
                throw new ReadFailure("invalid_model_path");
        if (existing && !Path.Exists(path)) throw new ReadFailure("model_unavailable");
        return path;
    }

    public static string Folder(string root, string name)
    {
        var path = Path.Combine(Check(root), name);
        Check(path, false);
        Directory.CreateDirectory(path);
        return Check(path);
    }

    public static void Space(string path, long extra)
    {
        if (extra is < 0 or > 30L << 30 ||
            new DriveInfo(Path.GetPathRoot(Check(path))!).AvailableFreeSpace < Reserve + extra)
            throw new ReadFailure("storage_budget");
    }

    public static FileStream Open(string path)
    {
        var input = new FileStream(Check(path), FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.SequentialScan);
        try
        {
            if (OperatingSystem.IsWindows()) Confirm(input.SafeFileHandle, false);
            return input;
        }
        catch { input.Dispose(); throw; }
    }

    public static byte[] Read(string path, int maxBytes)
    {
        using var input = Open(path);
        if (input.Length is <= 0 || input.Length > maxBytes) throw new ReadFailure("invalid_model");
        var bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    public static void New(string path, ReadOnlySpan<byte> content)
    {
        Check(path, false);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        file.Write(content);
        file.Flush(true);
    }

    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    [StructLayout(LayoutKind.Sequential)]
    struct FileData
    {
        public uint Attributes, Created1, Created2, Accessed1, Accessed2, Modified1, Modified2,
            Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandle", SetLastError = true)]
    static extern bool FileInfo(SafeFileHandle handle, out FileData data);

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern SafeFileHandle CreateDirectoryPin(string name, uint access, uint share,
        IntPtr security, uint creation, uint flags, IntPtr template);

    static void Confirm(SafeFileHandle handle, bool directory)
    {
        if (handle.IsInvalid || !FileInfo(handle, out var info) || (info.Attributes & 0x400u) != 0 ||
            ((info.Attributes & 0x10u) != 0) != directory || !directory && info.Links != 1)
            throw new ReadFailure("invalid_model_path");
    }

    public static SafeFileHandle PinDirectory(string path)
    {
        if (!OperatingSystem.IsWindows()) throw new ReadFailure("unsupported_platform");
        var handle = CreateDirectoryPin(Check(path), 0x80, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        try { Confirm(handle, true); return handle; }
        catch { handle.Dispose(); throw; }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int type, byte[] data, uint size);

    public static SafeFileHandle PinFile(string path)
    {
        if (!OperatingSystem.IsWindows()) throw new ReadFailure("unsupported_platform");
        var handle = CreateDirectoryPin(path, 0x80000000, 1, IntPtr.Zero, 3, 0x08200000, IntPtr.Zero);
        try
        {
            Confirm(handle, false);
            var metadata = new byte[256];
            if (!GetFileInformationByHandleEx(handle, 7, metadata, (uint)metadata.Length) ||
                BitConverter.ToUInt32(metadata, 0) != 0 || BitConverter.ToUInt32(metadata, 4) != 14 ||
                System.Text.Encoding.Unicode.GetString(metadata, 24, 14) != "::$DATA")
                throw new ReadFailure("invalid_model_path");
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }
}
