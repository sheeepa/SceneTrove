using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.StudioHost;

// A valid checksum is not authorization. On restore, re-read model dependencies from the
// declared tree. This reader never follows a key outside that model's original source group.
internal sealed class LibraryExchangeInspection(ArchiveFiles.Folder archive, string group,
    IReadOnlyDictionary<string, ArchiveFile> allowed, string? prefix = null) : IFormatInputs, IDisposable
{
    readonly Dictionary<string, FileStream> streams = new(StringComparer.Ordinal);

    public ValueTask<FormatFile?> FindAsync(string key, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!ArchiveFiles.Key(key) || !allowed.TryGetValue(group + key, out var item))
            return ValueTask.FromResult<FormatFile?>(null);
        return ValueTask.FromResult<FormatFile?>(new(key, item.Bytes, item.Sha256));
    }

    public async ValueTask<int> ReadAsync(FormatFile file, long offset, Memory<byte> buffer, CancellationToken ct)
    {
        if (offset < 0 || offset > file.Bytes || await FindAsync(file.Key, ct) != file)
            throw new ReadFailure("invalid_archive");
        if (!streams.TryGetValue(file.Key, out var input))
        {
            if (streams.Count >= 129) throw new ReadFailure("over_budget");
            input = archive.Open((prefix ?? "Files/" + group) + file.Key);
            streams.Add(file.Key, input);
        }
        return await RandomAccess.ReadAsync(input.SafeFileHandle, buffer, offset, ct);
    }

    internal static async Task VerifyAsync(IFormatInspector inspector, ArchiveFiles.Folder archive, ArchiveContents catalog,
        CancellationToken ct, bool plainFiles = false)
    {
        var items = catalog.Files.ToDictionary(e => e.Name, StringComparer.Ordinal);
        foreach (var member in catalog.Files.Where(f => Model(Extension(f.Name))))
        {
            ct.ThrowIfCancellationRequested();
            var group = member.Name[..33];
            var prefix=plainFiles ? (catalog.Files.Any(f=>!f.Name.StartsWith(group,StringComparison.Ordinal))?group:"") : null;
            using var source = new LibraryExchangeInspection(archive, group, items,prefix);
            var file = new FormatFile(member.Name[33..], member.Bytes, member.Sha256);
            var facts = await inspector.InspectAsync(new(file, false), source, ct);
            if (facts.Status is not ("ready" or "implicitScene") || facts.Kind != "model" ||
                facts.References.Any(d => !d.Available) ||
                !facts.References.Select(d => group + d.Key).ToHashSet(StringComparer.Ordinal).SetEquals(member.Needs))
                throw new ReadFailure("incomplete_dependencies");
        }
    }

    public void Dispose()
    {
        foreach (var input in streams.Values) input.Dispose();
    }
}
