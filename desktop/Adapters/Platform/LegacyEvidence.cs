using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

// Windows-only evidence from the previous desktop. Do not substitute a matching pathname,
// size, thumbnail or file hash for the original volume, file ID and creation time.
internal static class LegacyEvidence
{
    static void Windows()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new ReadFailure("platform_unverified");
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int kind, [Out] byte[] data, uint size);

    static byte[] Read(SafeFileHandle handle, int kind, int count)
    {
        Windows();
        byte[] data = new byte[count];
        if (!GetFileInformationByHandleEx(handle, kind, data, (uint)count))
            throw new ReadFailure("unsafe_file");
        return data;
    }

    internal static void SingleStream(SafeFileHandle handle)
    {
        var data = Read(handle, 7, 256);
        if (BitConverter.ToUInt32(data, 0) != 0 || BitConverter.ToUInt32(data, 4) != 14 ||
            System.Text.Encoding.Unicode.GetString(data, 24, 14) != "::$DATA")
            throw new ReadFailure("unsafe_file");
    }

    internal static byte[] DirectoryIdentity(SafeFileHandle handle)
    {
        var id = Read(handle, 18, 24);
        var basic = Read(handle, 0, 40);
        if (BitConverter.ToUInt64(id, 0) == 0 || id.AsSpan(8).IndexOfAnyExcept((byte)0) < 0)
            throw new ReadFailure("unsafe_file");
        return [.. id, .. basic.AsSpan(0, 8)];
    }

    internal static byte[] Stamp(SafeFileHandle handle, long length)
    {
        var id = DirectoryIdentity(handle);
        var basic = Read(handle, 0, 40);
        Span<byte> evidence = stackalloc byte[56];
        id.CopyTo(evidence);
        BinaryPrimitives.WriteInt64LittleEndian(evidence[32..], length);
        basic.AsSpan(16, 16).CopyTo(evidence[40..]);
        return SHA256.HashData(evidence);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Blob
    {
        public uint Size;
        public IntPtr Pointer;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy,
        IntPtr reserved, IntPtr prompt, uint flags, out Blob output);

    [DllImport("kernel32.dll")]
    static extern IntPtr LocalFree(IntPtr pointer);

    // Validate only known legacy receipt frames with the same Windows user's DPAPI key.
    // The resulting attestation never leaves the local verifier.
    internal static byte[] Receipt(byte[] raw)
    {
        Windows();
        if (raw.Length is <= 39 or > 4096 || !raw.AsSpan().StartsWith("SJREC01"u8) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(raw.AsSpan(0, raw.Length - 32)),
                raw.AsSpan(raw.Length - 32)))
            throw new ReadFailure("invalid_backup");
        var handle = GCHandle.Alloc(raw, GCHandleType.Pinned);
        try
        {
            var input = new Blob { Size = (uint)raw.Length - 39, Pointer = handle.AddrOfPinnedObject() + 7 };
            if (!CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out var output))
                throw new ReadFailure("invalid_backup");
            try
            {
                if (output.Pointer == IntPtr.Zero || output.Size is 0 or > 4096) throw new ReadFailure("invalid_backup");
                var data = new byte[checked((int)output.Size)];
                Marshal.Copy(output.Pointer, data, 0, data.Length);
                return data;
            }
            finally { LocalFree(output.Pointer); }
        }
        finally { handle.Free(); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint mode,
        uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle file, int type, ref int data, uint bytes);

    internal static void RetireScratch(string name, string expectedIdentity)
    {
        Windows();
        const string prefix = "scenetrove-v15-";
        string stem = Path.GetFileNameWithoutExtension(name);
        if (!stem.StartsWith(prefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(stem[prefix.Length..], "N", out _) || Path.GetExtension(name) != ".sqlite" ||
            !string.Equals(Path.GetDirectoryName(name), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())),
                StringComparison.OrdinalIgnoreCase)) throw new ReadFailure("unsafe_path");
        using var guard = CreateFileW(name, 0x10000 | 0x80, 0, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
        if (guard.IsInvalid || FileIdentity.Inspect(guard, name, false).Value != expectedIdentity)
            throw new ReadFailure("reconcile_required");
        SingleStream(guard);
        int disposition = 1;
        if (!SetFileInformationByHandle(guard, 4, ref disposition, sizeof(int)))
            throw new ReadFailure("reconcile_required");
    }
}
