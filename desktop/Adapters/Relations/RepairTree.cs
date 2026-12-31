using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.Adapters.Relations;

// Validate the exact tree including intermediate directories, volume, file identities and content.
// The proof deliberately excludes the top-level location so a checked no-replace move preserves it.
internal sealed class RepairTree
{
    private readonly string root;
    private readonly RepairFile[] files;
    private readonly Dictionary<string, HashSet<string>> directories = new(StringComparer.Ordinal);
    private sealed record Item(string Key, string Identity, long Modified, string? Digest);

    public RepairTree(string root, RepairFile[] files)
    {
        this.root = root;
        this.files = files;
        if (files.Length is < 1 or > 128 || files.Any(f => f.Bytes is <= 0 or > (48 << 20)) ||
            files.Sum(f => f.Bytes) > 128 << 20) throw new ReadFailure("over_budget");
        directories.Add("", new(StringComparer.Ordinal));
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var parts = file.Key.Split('/');
            if (parts.Length > 32 || file.Key.Length > 1024 ||
                parts.Any(part => part is "" or "." or ".." || part.EndsWith(' ') || part.EndsWith('.') ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
                throw new ReadFailure("unsafe_path");
            string folder = "";
            for (int i = 0; i < parts.Length; ++i)
            {
                string next = folder == "" ? parts[i] : folder + "/" + parts[i];
                var normalized = next.Normalize();
                if (names.TryGetValue(normalized, out var existing) &&
                    (existing != next || !directories.ContainsKey(next) || i == parts.Length - 1))
                    throw new ReadFailure("name_conflict");
                names[normalized] = next;
                directories[folder].Add(parts[i]);
                if (i < parts.Length - 1) directories.TryAdd(next, new(StringComparer.Ordinal));
                folder = next;
                if (directories.Count > 512) throw new ReadFailure("over_budget");
            }
        }
    }

    private string Local(string key) =>
        key == "" ? root : Path.Combine(root, key.Replace('/', Path.DirectorySeparatorChar));

    private static Identity DirectoryId(SafeFileHandle handle, string name, Identity area)
    {
        var id = FileIdentity.Inspect(handle, name, true);
        if (id.Volume != area.Volume) throw new ReadFailure("unsafe_path");
        return id;
    }

    private void Pin(Identity area, List<IDisposable> pins, bool create, List<Item> manifest, CancellationToken ct)
    {
        foreach (var key in directories.Keys.Where(k => k != "").OrderBy(k => k.Length))
        {
            ct.ThrowIfCancellationRequested();
            var path = Local(key);
            if (create) WindowsFileCommit.CreateNew(path);
            var handle = FileIdentity.DirectoryHandle(FileIdentity.Plain(path));
            pins.Add(handle);
            var id = DirectoryId(handle, path, area);
            manifest.Add(new(key, id.Value, 0, null));
        }
    }

    private void CheckNames()
    {
        foreach (var (folder, expected) in directories)
        {
            var actual = new DirectoryInfo(Local(folder)).EnumerateFileSystemInfos("*",
                new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false });
            int found = 0;
            foreach (var entry in actual)
            {
                if (!expected.Contains(entry.Name) || entry.LinkTarget != null ||
                    (entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    throw new ReadFailure("repair_conflict");
                found++;
            }
            if (expected.Count != found) throw new ReadFailure("repair_conflict");
        }
    }

    private static string Digest(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    public async Task CreateAsync(Identity area, SafeFileHandle folder, IReadOnlyDictionary<string, byte[]> inputs,
        Func<CancellationToken, Task> authorize, CancellationToken ct)
    {
        _ = DirectoryId(folder, root, area);
        var pins = new List<IDisposable>();
        try
        {
            Pin(area, pins, true, [], ct);
            foreach (var file in files)
            {
                ct.ThrowIfCancellationRequested();
                if (!inputs.TryGetValue(file.Key, out var bytes) || bytes.LongLength != file.Bytes ||
                    Digest(bytes) != file.Sha256) throw new ReadFailure("source_changed");
                var path = Local(file.Key);
                await authorize(ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.WriteThrough);
                if (FileIdentity.Inspect(stream.SafeFileHandle, path, false).Volume != area.Volume)
                    throw new ReadFailure("unsafe_file");
                // A cancellation is observed between complete files, never by overwriting a partial one.
                await stream.WriteAsync(bytes, CancellationToken.None).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            CheckNames();
        }
        finally { foreach (var pin in pins) pin.Dispose(); }
    }

    public async Task<RepairProof> CheckAsync(Identity area, SafeFileHandle folder,
        Func<IReadOnlyDictionary<string, byte[]>, CancellationToken, Task>? verify, CancellationToken ct)
    {
        var identity = DirectoryId(folder, root, area);
        var pins = new List<IDisposable>();
        var manifest = new List<Item>();
        var actual = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        try
        {
            Pin(area, pins, false, manifest, ct);
            CheckNames();
            foreach (var file in files.OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                var path = Local(file.Key);
                var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None,
                    65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
                pins.Add(input);
                var first = FileIdentity.Inspect(input.SafeFileHandle, path, false);
                if (first.Length != file.Bytes || first.Volume != area.Volume) throw new ReadFailure("repair_conflict");
                WindowsFileCommit.SingleDataStream(input.SafeFileHandle);
                string digest;
                if (verify != null)
                {
                    var bytes = new byte[(int)file.Bytes];
                    await input.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
                    digest = Digest(bytes);
                    actual.Add(file.Key, bytes);
                }
                else digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(input, ct).ConfigureAwait(false));
                if (digest != file.Sha256 || first != FileIdentity.Inspect(input.SafeFileHandle, path, false))
                    throw new ReadFailure("repair_conflict");
                manifest.Add(new(file.Key, first.Value, first.Modified, digest));
            }
            if (verify != null) await verify(actual, ct).ConfigureAwait(false);
            CheckNames();
            return new(area.Value, identity.Value, Digest(JsonSerializer.SerializeToUtf8Bytes(
                manifest.OrderBy(item => item.Key, StringComparer.Ordinal))));
        }
        finally { foreach (var pin in pins) pin.Dispose(); }
    }
}
