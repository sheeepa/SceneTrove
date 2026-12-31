using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

internal sealed record MigrateIdentity(string Owner, bool Backup, string FileId, long Bytes, string Sha256);

// Keep all guards open for the lifetime of an inspection or confirmation. SQLite
// sees a disposable verified snapshot, never an original library or its journals.
internal sealed class MigrateSource : IDisposable
{
    readonly Stack<IDisposable> handles = [];
    readonly FileStream database;
    readonly string path;
    readonly string owner;
    readonly Identity identity;
    readonly byte[]? proof;
    internal string Folder { get; }

    internal static SafeFileHandle Pin(string directory, Stack<IDisposable> pins)
    {
        var held = FileIdentity.DirectoryHandle(directory);
        pins.Push(held);
        FileIdentity.Inspect(held, directory, true);
        return held;
    }

    internal static byte[] Chain(string directory, Stack<IDisposable> pins)
    {
        var path = FileIdentity.Plain(directory);
        var parents = new Stack<string>();
        for (var p = new DirectoryInfo(path); p != null; p = p.Parent) parents.Push(p.FullName);
        if (parents.Count > 256) throw new ReadFailure("unsafe_path");
        List<byte> ids = [];
        foreach (var ancestor in parents)
            ids.AddRange(LegacyEvidence.DirectoryIdentity(Pin(ancestor, pins)));
        return ids.ToArray();
    }

    FileStream Guard(string file, bool exclusive = false)
    {
        if (new FileInfo(file).LinkTarget != null) throw new ReadFailure("unsafe_file");
        var stream = File.Open(file, FileMode.Open, FileAccess.Read, exclusive ? FileShare.None : FileShare.Read);
        handles.Push(stream);
        FileIdentity.Inspect(stream.SafeFileHandle, file, false);
        LegacyEvidence.SingleStream(stream.SafeFileHandle);
        return stream;
    }

    byte[] Small(string name)
    {
        var stream = Guard(Path.Combine(Folder, name));
        if (stream.Length is <= 0 or > 4096) throw new ReadFailure("invalid_backup");
        byte[] result = new byte[(int)stream.Length];
        stream.ReadExactly(result);
        return result;
    }

    internal MigrateSource(string source)
    {
        if (!OperatingSystem.IsWindows()) throw new ReadFailure("platform_unverified");
        Folder = FileIdentity.Plain(source);
        path = Path.Combine(Folder, "NativeLibrary", "library.sqlite");
        try
        {
            Chain(Folder, handles);
            Pin(FileIdentity.Plain(Path.GetDirectoryName(path)!), handles);
            if (Path.Exists(Path.Combine(Folder, "NativeTrial.id")) ||
                Path.Exists(Path.Combine(Folder, ManagedHomes.Marker))) throw new ReadFailure("invalid_legacy");
            owner = Encoding.ASCII.GetString(Small("NativeLibrary.id"));
            if (!Guid.TryParseExact(owner, "N", out _)) throw new ReadFailure("invalid_legacy");
            if (Path.Exists(Path.Combine(Folder, "NativeBackup.proof")))
            {
                if (Directory.EnumerateFileSystemEntries(Folder).Count() != 3)
                    throw new ReadFailure("invalid_backup");
                proof = LegacyEvidence.Receipt(Small("NativeBackup.proof"));
            }
            else
            {
                if (!Path.GetFileName(Folder).Equals("LibraryData", StringComparison.OrdinalIgnoreCase))
                    throw new ReadFailure("invalid_legacy");
                var lease = Guard(Path.Combine(Folder, "NativeLibrary", "library.lock"), true);
                if (lease.Length != 0) throw new ReadFailure("invalid_legacy");
                CheckMembers();
                if (Encoding.ASCII.GetString(Small("Shijing.Light15")) != owner)
                    throw new ReadFailure("invalid_legacy");
                if (Path.Exists(Path.Combine(Folder, "Recovery.started")) ||
                    Path.Exists(Path.Combine(Folder, "Recovery.checked")))
                {
                    string[] receipt = Encoding.ASCII.GetString(LegacyEvidence.Receipt(Small("Recovery.checked"))).Split(' ');
                    if (!Small("Recovery.started").AsSpan().SequenceEqual("shijing/local/1"u8) ||
                        receipt.Length != 7 || receipt[0] != "native-copy-1" || receipt[1] != owner ||
                        receipt.Skip(2).Any(s => !ulong.TryParse(s, out _))) throw new ReadFailure("invalid_legacy");
                }
            }
            CheckMembers();
            database = Guard(path);
            identity = FileIdentity.Inspect(database.SafeFileHandle, path, false);
            if (identity.Length is < 512 or > (30L << 30)) throw new ReadFailure("storage_budget");
        }
        catch (IOException)
        {
            Dispose();
            throw new ReadFailure("close_legacy_library");
        }
        catch { Dispose(); throw; }
    }

    void CheckMembers()
    {
        foreach (var item in Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(path)!))
        {
            var name = Path.GetFileName(item);
            if (name == "library.sqlite" || proof == null && name == "library.lock") continue;
            if (name is "library.sqlite-wal" or "library.sqlite-shm" or "library.sqlite-journal")
                throw new ReadFailure("legacy_journal");
            throw new ReadFailure("invalid_legacy");
        }
    }

    internal void Recheck()
    {
        CheckMembers();
        if (identity != FileIdentity.Inspect(database.SafeFileHandle, path, false))
            throw new ReadFailure("source_changed");
    }

    internal async Task<MigrateIdentity> VerifyAsync(CancellationToken ct)
    {
        Recheck();
        database.Position = 0;
        byte[] digest = await SHA256.HashDataAsync(database, ct).ConfigureAwait(false);
        if (proof != null)
        {
            byte[] bytes = new byte[8];
            BinaryPrimitives.WriteInt64BigEndian(bytes, identity.Length);
            byte[] expected = [.. "shijing-native-backup-1\0"u8, .. Encoding.ASCII.GetBytes(owner), .. bytes, .. digest];
            if (!CryptographicOperations.FixedTimeEquals(proof, expected)) throw new ReadFailure("invalid_backup");
        }
        Recheck();
        return new(owner, proof != null, identity.Value, identity.Length, Convert.ToHexString(digest));
    }

    internal async Task<LegacySnapshot> ReadAsync(MigrateIdentity verified, CancellationToken ct)
    {
        Recheck();
        var temp = FileIdentity.Plain(Path.GetTempPath());
        if (temp.Equals(Folder, FileIdentity.Compare) ||
            temp.StartsWith(Folder + Path.DirectorySeparatorChar, FileIdentity.Compare)) throw new ReadFailure("overlap");
        if (new DriveInfo(Path.GetPathRoot(temp)!).AvailableFreeSpace < (80L << 30) + identity.Length + (64L << 20))
            throw new ReadFailure("storage_budget");
        using var hold = FileIdentity.DirectoryHandle(temp);
        FileIdentity.Inspect(hold, temp, true);
        var name = Path.Combine(temp, "scenetrove-v15-" + Guid.NewGuid().ToString("N") + ".sqlite");
        string? fileId = null;
        try
        {
            using var snapshot = File.Open(name, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read);
            fileId = FileIdentity.Inspect(snapshot.SafeFileHandle, name, false).Value;
            database.Position = 0;
            await database.CopyToAsync(snapshot, ct).ConfigureAwait(false);
            snapshot.Flush(true);
            snapshot.Position = 0;
            if (snapshot.Length != verified.Bytes ||
                Convert.ToHexString(await SHA256.HashDataAsync(snapshot, ct).ConfigureAwait(false)) != verified.Sha256)
                throw new ReadFailure("invalid_backup");
            var result = LegacySnapshot.Read(name, owner, ct);
            Recheck();
            return result;
        }
        finally
        {
            if (fileId != null) LegacyEvidence.RetireScratch(name, fileId);
        }
    }

    public void Dispose()
    {
        while (handles.TryPop(out var handle)) handle.Dispose();
    }
}
