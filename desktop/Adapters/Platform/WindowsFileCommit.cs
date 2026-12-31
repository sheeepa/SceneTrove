using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

internal static class WindowsFileCommit
{
    public static void Require()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) throw new ReadFailure("platform_unverified");
    }

    public static void CreateNew(string path)
    {
        Require();
        if (!CreateDirectoryW(path, IntPtr.Zero)) throw new ReadFailure("repair_conflict");
    }

    public static SafeFileHandle Movable(string path)
    {
        Require();
        // DELETE + FILE_READ_ATTRIBUTES, no inherited delete sharing, open the name itself.
        var handle = CreateFileW(path, 0x10080, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (!handle.IsInvalid) return handle;
        handle.Dispose();
        throw new ReadFailure("repair_conflict");
    }

    public static void Rename(SafeFileHandle held, string destination)
    {
        Require();
        if (!Path.IsPathFullyQualified(destination) || destination.Length > 32760)
            throw new ReadFailure("unsafe_path");
        var name = Encoding.Unicode.GetBytes(destination);
        // FILE_RENAME_INFO on Windows x64. ReplaceIfExists and RootDirectory are both zero.
        var buffer = new byte[24 + name.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(16), name.Length);
        name.CopyTo(buffer, 20);
        if (!SetFileInformationByHandle(held, 3, buffer, (uint)buffer.Length))
            throw new ReadFailure("repair_conflict");
    }

    public static void SingleDataStream(SafeFileHandle handle)
    {
        var data = new byte[512];
        if (!GetFileInformationByHandleEx(handle, 7, data, (uint)data.Length) ||
            BinaryPrimitives.ReadUInt32LittleEndian(data) != 0 ||
            BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(4)) != 14 ||
            Encoding.Unicode.GetString(data, 24, 14) != "::$DATA") throw new ReadFailure("repair_conflict");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateDirectoryW(string path, IntPtr security);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share,
        IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, [In] byte[] data, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, [Out] byte[] data, uint size);
}
