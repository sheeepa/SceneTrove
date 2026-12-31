using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

// Leases do not follow links and never grant file access based solely on a string prefix.
internal static class ArchiveFiles
{
    static void Windows()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) throw new ReadFailure("platform_unverified");
    }

    internal static bool Key(string? key)
    {
        if (key is not { Length: >= 1 and <= 4096 } || key.Any(char.IsControl) ||
            key.IndexOfAny(['\\', ':', '*', '?', '"', '<', '>', '|']) >= 0) return false;
        string[] parts = key.Split('/');
        if (parts.Length > 130) return false;
        foreach (string part in parts)
        {
            if (part.Length is 0 or > 255 || part.EndsWith(' ') || part.EndsWith('.')) return false;
            string stem = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
            if (stem is "NUL" or "AUX" or "CON" or "PRN" or "CONIN$" or "CONOUT$" ||
                stem.Length == 4 && stem[..3] is "LPT" or "COM" && "0123456789¹²³".Contains(stem[3]))
                return false;
        }
        return true;
    }

    internal sealed class Folder : IDisposable
    {
        readonly Stack<SafeFileHandle> pins = new();
        readonly Dictionary<string, Identity> held = new(StringComparer.OrdinalIgnoreCase);
        public string Name { get; }
        public Identity Identity => held[Name];

        public Folder(string path)
        {
            Windows();
            Name = FileIdentity.Plain(path);
            var parents = new Stack<string>();
            for (var d = new DirectoryInfo(Name); d != null; d = d.Parent) parents.Push(d.FullName);
            try { foreach (string p in parents) Pin(p); }
            catch { Dispose(); throw; }
        }

        void Pin(string path)
        {
            if (held.ContainsKey(path)) return;
            if (pins.Count >= 4096) throw new ReadFailure("over_budget");
            var handle = FileIdentity.DirectoryHandle(path);
            pins.Push(handle);
            var info = FileIdentity.Inspect(handle, path, true);
            if (held.Count != 0 && held.First().Value.Volume != info.Volume) throw new ReadFailure("unsupported_volume");
            held.Add(path, info);
        }

        string FileName(string key, bool createParents)
        {
            if (!Key(key)) throw new ReadFailure("unsafe_path");
            var parts = key.Split('/');
            string current = Name;
            for (int i = 0; i < parts.Length - 1; ++i)
            {
                current = Path.Combine(current, parts[i]);
                if (createParents && !held.ContainsKey(current)) FileIdentity.Create(current);
                Pin(current);
            }
            string full = Path.Combine(current, parts[^1]);
            if (new FileInfo(full).LinkTarget != null) throw new ReadFailure("unsafe_file");
            return full;
        }

        public FileStream Open(string key, bool exclusive = false)
        {
            string path = FileName(key, false);
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                exclusive ? FileShare.None : FileShare.Read, 65536, FileOptions.Asynchronous);
            try
            {
                if (FileIdentity.Inspect(stream.SafeFileHandle, path, false).Volume != Identity.Volume)
                    throw new ReadFailure("unsupported_volume");
                LegacyEvidence.SingleStream(stream.SafeFileHandle);
                return stream;
            }
            catch { stream.Dispose(); throw; }
        }

        public FileStream Create(string key)
        {
            string path = FileName(key, true);
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            try
            {
                if (FileIdentity.Inspect(stream.SafeFileHandle, path, false).Volume != Identity.Volume)
                    throw new ReadFailure("unsupported_volume");
                return stream;
            }
            catch { stream.Dispose(); throw; }
        }

        public byte[] Small(string key, int limit)
        {
            using var stream = Open(key);
            if (stream.Length is <= 0 || stream.Length > limit) throw new ReadFailure("invalid_record");
            var data = new byte[(int)stream.Length];
            stream.ReadExactly(data);
            return data;
        }

        public void CheckTree(IEnumerable<string> expected, CancellationToken ct)
        {
            var files = expected.ToHashSet(StringComparer.Ordinal);
            var folders = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in files)
            {
                if (!Key(key)) throw new ReadFailure("unsafe_path");
                for (int i = key.IndexOf('/'); i != -1; i = key.IndexOf('/', i + 1))
                    folders.Add(key[..i]);
            }
            Stack<string> pending = new();
            pending.Push(Name);
            while (pending.TryPop(out string? path))
            {
                ct.ThrowIfCancellationRequested();
                Pin(path);
                foreach (var entry in new DirectoryInfo(path).EnumerateFileSystemInfos())
                {
                    ct.ThrowIfCancellationRequested();
                    if (entry.LinkTarget != null || (entry.Attributes & (FileAttributes.ReparsePoint |
                        FileAttributes.Offline | FileAttributes.Device)) != 0) throw new ReadFailure("unsafe_path");
                    string key = Path.GetRelativePath(Name, entry.FullName).Replace('\\', '/');
                    if (entry is DirectoryInfo && folders.Remove(key)) pending.Push(entry.FullName);
                    else if (entry is DirectoryInfo || !files.Remove(key)) throw new ReadFailure("archive_changed");
                }
            }
            if (files.Count > 0 || folders.Count > 0) throw new ReadFailure("archive_changed");
        }

        public void Dispose()
        {
            while (pins.TryPop(out var handle)) handle.Dispose();
        }
    }

    internal sealed class ClosedLibrary : IDisposable
    {
        readonly Folder folder;
        readonly FileStream lease;
        readonly FileStream database;
        public string Id { get; }
        public string FileName => database.Name;
        public string Stamp { get; }

        public ClosedLibrary(string path)
        {
            folder = new Folder(path);
            try
            {
                var choice = new ManagedHomes(folder.Name, folder.Name).Reconnect(folder.Name);
                Id = choice.ExistingId ?? throw new ReadFailure("invalid_library");
                if (Encoding.ASCII.GetString(folder.Small(ManagedHomes.Marker, 32)) != Id)
                    throw new ReadFailure("invalid_library");
                try { lease = folder.Open("Catalog/owner.lock", true); }
                catch (IOException) { throw new ReadFailure("library_busy"); }
                if (lease.Length != 0) throw new ReadFailure("invalid_library");
                database = folder.Open("Catalog/studio.sqlite");
                Stamp = StampOf();
                Check();
            }
            catch { Dispose(); throw; }
        }

        string StampOf() => Convert.ToHexString(LegacyEvidence.Stamp(database.SafeFileHandle, database.Length));

        public void Check()
        {
            if (StampOf() != Stamp || Encoding.ASCII.GetString(folder.Small(ManagedHomes.Marker, 32)) != Id)
                throw new ReadFailure("stale_snapshot");
            if (Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(FileName)!).Any(name =>
                Path.GetFileName(name) is not ("studio.sqlite" or "owner.lock"))) throw new ReadFailure("library_busy");
        }

        public void Dispose()
        {
            database?.Dispose();
            lease?.Dispose();
            folder.Dispose();
        }
    }

    internal static void Space(string parent, long bytes)
    {
        if (bytes is < 0 or > (30L << 30) ||
            new DriveInfo(Path.GetPathRoot(parent)!).AvailableFreeSpace < (80L << 30) + bytes + (64L << 20))
            throw new ReadFailure("storage_budget");
    }

    internal static async Task<string> CopyAsync(FileStream input, Stream? output, long bytes,
        string digest, CancellationToken ct)
    {
        var original = FileIdentity.Inspect(input.SafeFileHandle, input.Name, false);
        if (original.Length != bytes || bytes <= 0) throw new ReadFailure("source_changed");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[256 * 1024];
        long consumed = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            if ((consumed += count) > bytes) throw new ReadFailure("source_changed");
            hash.AppendData(buffer, 0, count);
            if (output != null) await output.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
        }
        string observed = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (consumed != bytes || observed != digest ||
            FileIdentity.Inspect(input.SafeFileHandle, input.Name, false) != original)
            throw new ReadFailure("source_changed");
        if(output is FileStream file)file.Flush(true);
        return observed;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint mode,
        uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle file, int type, byte[] data, uint bytes);

    // The rename binds an already-created directory by handle and never sets ReplaceIfExists.
    internal static void Publish(string staging, string expectedId, string destination,
        CancellationToken? restoreCancellation=null)
    {
        Windows();
        using var parent = new Folder(Path.GetDirectoryName(destination)!);
        if (!Path.IsPathFullyQualified(destination) || Path.GetFullPath(destination) != destination ||
            !Key(Path.GetFileName(destination)) || Path.Exists(destination) || new DirectoryInfo(destination).LinkTarget != null)
            throw new ReadFailure("conflict");
        using var source = CreateFileW(FileIdentity.Win32Path(FileIdentity.Plain(staging)), 0x10000 | 0x80, 3,
            IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if (source.IsInvalid) throw new ReadFailure("conflict");
        var id = FileIdentity.Inspect(source, staging, true);
        if (id.Value != expectedId || id.Volume != parent.Identity.Volume)
            throw new ReadFailure("source_changed");
        byte[] path = Encoding.Unicode.GetBytes(destination);
        var buffer = new byte[24 + path.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer.AsSpan(16), path.Length);
        path.CopyTo(buffer, 20);
        for(int attempt=0;;attempt++)
        {
            restoreCancellation?.ThrowIfCancellationRequested();
            if(SetFileInformationByHandle(source,3,buffer,(uint)buffer.Length))break;
            int error=Marshal.GetLastWin32Error();
            // On Windows even a short-lived reader of a child can block a directory rename.
            // Only a restore can wait. Keep the same source and parent handles, never replace.
            if(restoreCancellation is not {} token || error is not (5 or 32 or 33) || attempt>=4)
                throw new ReadFailure("conflict");
            if(token.WaitHandle.WaitOne(25<<attempt))token.ThrowIfCancellationRequested();
            if(Path.Exists(destination) || new DirectoryInfo(destination).LinkTarget!=null)
                throw new ReadFailure("conflict");
            if(!Directory.Exists(staging) || FileIdentity.Inspect(source,staging,true)!=id)
                throw new ReadFailure("source_changed");
        }
        if (FileIdentity.Inspect(source, destination, true).Value != expectedId)
            throw new ReadFailure("reconcile_required");
    }
}
