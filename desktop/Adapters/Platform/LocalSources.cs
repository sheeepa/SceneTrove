using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.Adapters.Platform;

public sealed class LocalSources : ISourceFiles, IInputFactory
{
    public string LocalFolder(string directory)
    {
        var path = FileIdentity.Plain(directory);
        for (var d=new DirectoryInfo(path); d!=null; d=d.Parent)
            if (d.Name.StartsWith('.') &&
                d.Name.EndsWith(".pending",StringComparison.OrdinalIgnoreCase)) throw new ReadFailure("unsafe_path");
        if (new DirectoryInfo(path).Parent == null) throw new ReadFailure("unsafe_path");
        return path;
    }

    public bool Overlaps(string first, string second)
    {
        static string Root(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p)) + Path.DirectorySeparatorChar;
        return Root(first).StartsWith(Root(second), FileIdentity.Compare) ||
            Root(second).StartsWith(Root(first), FileIdentity.Compare);
    }

    public string RootIdentity(string folder)
    {
        var path = LocalFolder(folder);
        using var handle = FileIdentity.DirectoryHandle(path);
        return FileIdentity.Inspect(handle, path, true).Value;
    }

    public bool DirectoryMatches(LinkedRoot source,string relative,string identity)
    {
        if (relative.Length==0) return source.Identity==identity && Current(source);
        if (!ValidKey(relative)) return false;
        try { return RootIdentity(Path.Combine(source.Path,relative))==identity; }
        catch (Exception e) when(e is IOException or ReadFailure or UnauthorizedAccessException) { return false; }
    }
    public bool Current(LinkedRoot source)
    {
        try { return source.Linked && source.Identity == RootIdentity(source.Path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ReadFailure) { return false; }
    }

    public IEnumerable<string> Enumerate(LinkedRoot source, CancellationToken ct)
    {
        if (!Current(source)) throw new ReadFailure("offline");
        var pending = new Stack<string>();
        pending.Push(source.Path);
        using var root = FileIdentity.DirectoryHandle(source.Path);
        var expected = FileIdentity.Inspect(root,source.Path,true);
        if (expected.Value != source.Identity) throw new ReadFailure("offline");
        while (pending.TryPop(out var folder))
        {
            ct.ThrowIfCancellationRequested();
            using var pin = FileIdentity.DirectoryHandle(FileIdentity.Plain(folder));
            if (FileIdentity.Inspect(pin, folder, true).Volume != expected.Volume)
                throw new ReadFailure("unsupported_volume");
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos().OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                ct.ThrowIfCancellationRequested();
                if ((entry.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Device)) != 0 ||
                    entry.LinkTarget != null) continue;
                if (entry is DirectoryInfo)
                {
                    // Never scan derived libraries, engine caches or an in-progress managed publication.
                    if (entry.Name.StartsWith('.') &&
                        entry.Name.EndsWith(".pending",StringComparison.OrdinalIgnoreCase) || entry.Name is ".git" or "DerivedDataCache" or "Intermediate" or "Saved" or "Binaries" or
                        "WorkshopCopies" or "RepairCopies" or "ModelsV1" || File.Exists(Path.Combine(entry.FullName,"NativeLibrary.id")) ||
                        File.Exists(Path.Combine(entry.FullName,ManagedHomes.Marker)) ||
                        entry.Name.Equals("LibraryData",StringComparison.OrdinalIgnoreCase) &&
                        File.Exists(Path.Combine(entry.FullName,"Catalog","studio.sqlite"))) continue;
                    pending.Push(entry.FullName);
                    continue;
                }
                var key = Path.GetRelativePath(source.Path, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');
                if (ValidKey(key)) yield return key;
            }
        }
    }

    static bool ValidKey(string key) => key is {Length: >0 and <=4096} && !key.Contains('\\') &&
        !key.Contains(':') && !key.Any(char.IsControl) && key.Split('/').All(s => s is not ("" or "." or "..") &&
        !s.EndsWith('.') && !s.EndsWith(' '));

    // An empty digest means not yet read. This differs from the SHA-256 of a zero-length file.
    public SourceFile Discover(LinkedRoot source,string key)
    {
        using var opened=new Pinned(source,key);
        var now=opened.Identity;
        opened.Check();
        return new(key,now.Value,now.Length,now.Modified,opened.Parent,"",now.Changes);
    }

    public async ValueTask<SourceFile> ObserveAsync(LinkedRoot source, string key, SourceFile? prior, CancellationToken ct)
    {
        using var opened = new Pinned(source,key);
        var current = opened.Identity;
        var digest = prior is {Sha256.Length:64} && opened.Matches(prior) ? prior.Sha256 : await opened.DigestAsync(ct);
        opened.Check();
        return new(key,current.Value,current.Length,current.Modified,opened.Parent,digest,current.Changes);
    }

    public bool Unchanged(LinkedRoot source, SourceFile file)
    {
        try { using var opened = new Pinned(source,file.Key); return opened.Matches(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ReadFailure) { return false; }
    }

    public async Task<byte[]> ReadAsync(LinkedRoot source, SourceFile file, int maximum, CancellationToken ct)
    {
        if (file.Bytes > maximum || file.Bytes < 0) throw new ReadFailure("over_budget");
        using var opened = new Pinned(source,file.Key);
        if (!opened.Matches(file)) throw new ReadFailure("stale_snapshot");
        var bytes = new byte[checked((int)file.Bytes)];
        await opened.Stream.ReadExactlyAsync(bytes,ct);
        opened.Check();
        if (!string.Equals(file.Sha256,Convert.ToHexString(SHA256.HashData(bytes)),StringComparison.OrdinalIgnoreCase))
            throw new ReadFailure("stale_snapshot");
        return bytes;
    }

    public IAuthorizedInputs For(LinkedRoot source, IReadOnlyDictionary<string,SourceFile> files) => new Inputs(source, files);

    sealed class Pinned : IDisposable
    {
        readonly List<SafeFileHandle> pins = [];
        readonly string path;
        public string Parent { get; } = "";
        public FileStream Stream { get; } = null!;
        public Identity Identity { get; }

        public Pinned(LinkedRoot source, string key)
        {
            if (!source.Linked || !source.Online || !ValidKey(key)) throw new ReadFailure("not_available");
            path = FileIdentity.Plain(source.Path);
            try
            {
                var parts = key.Split('/');
                ulong? volume = null;
                for (int i=0; i<parts.Length; ++i)
                {
                    var hold = FileIdentity.DirectoryHandle(path);
                    pins.Add(hold);
                    var info = FileIdentity.Inspect(hold,path,true);
                    volume ??= info.Volume;
                    if (i == 0 && source.Identity != info.Value || info.Volume != volume) throw new ReadFailure("not_available");
                    Parent = info.Value;
                    path = Path.Combine(path,parts[i]);
                }
                if (new FileInfo(path).LinkTarget != null || (File.GetAttributes(path) &
                    (FileAttributes.Directory | FileAttributes.Offline | FileAttributes.ReparsePoint)) != 0)
                    throw new ReadFailure("unsafe_file");
                Stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous);
                Identity = FileIdentity.Inspect(Stream.SafeFileHandle,path,false);
                if (Identity.Volume != volume) throw new ReadFailure("unsupported_volume");
            }
            catch { Dispose(); throw; }
        }

        public bool Matches(SourceFile file) => file.Identity == Identity.Value && file.Bytes == Identity.Length &&
            file.Modified == Identity.Modified && file.DirectoryIdentity == Parent && file.Changes == Identity.Changes;

        public void Check()
        {
            if (Identity != FileIdentity.Inspect(Stream.SafeFileHandle,path,false)) throw new ReadFailure("stale_snapshot");
        }
        public async Task<string> DigestAsync(CancellationToken ct) =>
            Convert.ToHexString(await SHA256.HashDataAsync(Stream,ct)).ToLowerInvariant();
        public void Dispose()
        {
            Stream?.Dispose();
            foreach (var handle in pins) handle.Dispose();
        }
    }

    sealed class Inputs(LinkedRoot source, IReadOnlyDictionary<string,SourceFile> files) : IAuthorizedInputs
    {
        readonly Dictionary<string,Pinned> open = new(StringComparer.Ordinal);
        readonly Dictionary<string,string> hashes = new(StringComparer.Ordinal);
        public async ValueTask<FormatFile?> FindAsync(string key, CancellationToken ct)
        {
            if (!ValidKey(key) || !files.TryGetValue(key,out var record) || record.Key != key) return null;
            if (!open.ContainsKey(key))
            {
                if (open.Count >= 128) throw new ReadFailure("over_budget");
                var file = new Pinned(source,key);
                try
                {
                    if (!file.Matches(record)) throw new ReadFailure("stale_snapshot");
                    var hash=await file.DigestAsync(ct);
                    file.Check();
                    if (record.Sha256.Length!=0 && hash!=record.Sha256) throw new ReadFailure("stale_snapshot");
                    hashes.Add(key,hash);
                    open.Add(key,file);
                }
                catch { file.Dispose(); throw; }
            }
            return new(key,record.Bytes,hashes[key]);
        }

        public async ValueTask<int> ReadAsync(FormatFile file, long offset, Memory<byte> buffer, CancellationToken ct)
        {
            if (offset < 0 || offset > file.Bytes || await FindAsync(file.Key,ct) != file)
                throw new ReadFailure("unsafe_range");
            return await RandomAccess.ReadAsync(open[file.Key].Stream.SafeFileHandle,buffer,offset,ct);
        }
        public void Check()
        {
            foreach (var file in open.Values) file.Check();
        }
        public ValueTask DisposeAsync()
        {
            foreach (var file in open.Values) file.Dispose();
            open.Clear();
            return ValueTask.CompletedTask;
        }
    }
}
