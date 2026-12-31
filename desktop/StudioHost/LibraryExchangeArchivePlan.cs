using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.StudioHost;

internal sealed record ArchiveFile(AssetReference Asset, string Name, long Bytes, string Sha256, bool Selected,
    string Rights, string[] Needs);
internal sealed record ArchiveContents(int Format, string Id, string LibraryId, ArchiveFile[] Files,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] SessionBinding? Binding=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] NativeSet? Native=null);
internal sealed record ArchiveSource(LinkedRoot Root, SourceFile File);
internal sealed record ArchiveOperation(string Ticket, string Parent, string Target, string ParentIdentity,
    ArchiveContents Document, string Digest, long Expires, string? RestoreFrom, CatalogStamp? Stamp,
    Dictionary<string, ArchiveSource> Sources, string? RestoreIdentity);

internal static class ArchivePreflight
{
    internal const string Manifest = "SceneTroveArchive.json";
    internal const string Seal = "SHA256SUMS.txt";
    static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 12,
        AllowDuplicateProperties = false, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
    };

    static bool FileKind(string key) => Known(key) && Extension(key) is not ("uplugin" or "uproject");
    static bool Digest(string? hash) => hash is { Length: 64 } && hash.All(char.IsAsciiHexDigit);
    internal static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal static byte[] Encode(ArchiveContents contents) => JsonSerializer.SerializeToUtf8Bytes(contents, Json);

    internal static string? Permission(ManagedSession session, AssetReference item)
    {
        var rights = session.Documents.For(item);
        return RelationProjection.MayCopy(rights, item) ? Hash(JsonSerializer.SerializeToUtf8Bytes(rights)) : null;
    }

    internal static void Validate(ArchiveContents contents)
    {
        bool supported=contents.Format==1 && contents.Binding==null ||
            contents.Format==2 && contents.Binding is {ExpiresUtc:>0,Endpoint:{} endpoint} && HostRegistration.Supported(endpoint);
        if (!supported || !Guid.TryParseExact(contents.Id, "N", out _) ||
            !Guid.TryParseExact(contents.LibraryId, "N", out _) || contents.Files is not { Length: >= 1 and <= 2048 })
            throw new ReadFailure("invalid_archive");
        contents.Native?.Validate(contents);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new Dictionary<string, ArchiveFile>(StringComparer.Ordinal);
        int selected = 0;
        foreach (var item in contents.Files)
        {
            if (item == null || !ArchiveFiles.Key(item.Name) || !FileKind(item.Name) ||
                item.Name.IndexOf('/') is not 32 || !Guid.TryParseExact(item.Name[..32], "N", out _) ||
                !names.Add(item.Name.Normalize()) || !files.TryAdd(item.Name, item) ||
                !Guid.TryParseExact(item.Asset.AssetId, "N", out _) || item.Asset.LibraryId != contents.LibraryId ||
                !long.TryParse(item.Asset.Revision, out var rev) || rev <= 0 || item.Bytes is <= 0 or > (30L << 30) ||
                !Digest(item.Sha256) || !Digest(item.Rights) || item.Needs is not { Length: <= 2048 } ||
                item.Needs.Any(string.IsNullOrEmpty)) throw new ReadFailure("invalid_archive");
            if (item.Selected)
            {
                string type = Extension(item.Name);
                if (!Image(type) && !Model(type) && type != "uasset") throw new ReadFailure("invalid_archive");
                selected++;
            }
            if (Extension(item.Name) is not ("uasset" or "umap") && !Model(Extension(item.Name)) &&
                item.Needs.Length != 0) throw new ReadFailure("invalid_archive");
        }
        if (selected is < 1 or > 128 || contents.Files.DistinctBy(f => f.Asset).Count() != files.Count ||
            contents.Files.Sum(f => f.Bytes) > 30L << 30 || Encode(contents).Length > 4 << 20)
            throw new ReadFailure("over_budget");
        var visited = new HashSet<string>();
        var pending = new Queue<string>(contents.Files.Where(f => f.Selected).Select(f => f.Name));
        while (pending.TryDequeue(out var name))
        {
            if (!visited.Add(name)) continue;
            if (!files.TryGetValue(name, out var file)) throw new ReadFailure("incomplete_dependencies");
            foreach (var target in file.Needs)
            {
                if (!target.StartsWith(name[..33], StringComparison.Ordinal)) throw new ReadFailure("invalid_archive");
                pending.Enqueue(target);
            }
        }
        if (visited.Count != files.Count) throw new ReadFailure("invalid_archive");
    }

    internal static ArchiveContents Read(ArchiveFiles.Folder folder, CancellationToken ct)
    {
        byte[] data = folder.Small(Manifest, 4 << 20);
        if (Encoding.ASCII.GetString(folder.Small(Seal, 256)) != Hash(data) + "  " + Manifest + "\n")
            throw new ReadFailure("archive_changed");
        ArchiveContents contents;
        try { contents = JsonSerializer.Deserialize<ArchiveContents>(data, Json) ?? throw new ReadFailure("invalid_archive"); }
        catch (JsonException) { throw new ReadFailure("invalid_archive"); }
        Validate(contents);
        if (!Encode(contents).AsSpan().SequenceEqual(data)) throw new ReadFailure("invalid_archive");
        folder.CheckTree(contents.Files.Select(f => "Files/" + f.Name).Append(Manifest).Append(Seal), ct);
        return contents;
    }

    internal static async Task<Inventory> VerifySelectedAsync(ManagedSession session,Inventory view,AssetReference[] picks,CancellationToken ct)
    {
        var disk=new LocalSources();
        var verified=new List<VerifiedContent>();
        var items=view.Assets.ToDictionary(a=>a.Reference(session.LibraryId));
        foreach (var pick in picks)
        {
            ct.ThrowIfCancellationRequested();
            if (!items.TryGetValue(pick,out var item)) throw new ReadFailure("not_available");
            if (item.File.Sha256.Length!=0) continue;
            var root=view.Roots.Single(r=>r.Id==item.SourceId);
            var observed=await disk.ObserveAsync(root,item.File.Key,null,ct);
            if (item.File!=(observed with {Sha256=""})) throw new ReadFailure("source_changed");
            verified.Add(new(item,observed.Sha256));
        }
        ct.ThrowIfCancellationRequested();
        if (verified.Count==0) return view;
        var expected=session.Catalog.ConfirmContent(view.Stamp,verified.ToArray());
        var current=session.Catalog.Snapshot();
        return current.Stamp==expected ? current : throw new ReadFailure("stale_snapshot");
    }

    internal static async Task<(ArchiveContents Document,Inventory View)> CollectAsync(ManagedSession session, Inventory view, AssetReference[] picks,
        Dictionary<string, ArchiveSource> sources, HashSet<string> issues, CancellationToken ct,bool nativeReceiver=false)
    {
        var selected = picks.ToHashSet();
        var available = view.Assets.ToDictionary(a => a.Reference(view.Stamp.LibraryId));
        var roots = view.Roots.ToDictionary(r => r.Id);
        var keys = view.Assets.ToDictionary(a => (a.SourceId, a.File.Key));
        var queued = new Queue<AssetReference>(picks);
        var seen = new HashSet<AssetReference>();
        var output = new List<ArchiveFile>();
        var disk = new LocalSources();
        while (queued.TryDequeue(out var asset))
        {
            ct.ThrowIfCancellationRequested();
            if (!seen.Add(asset)) continue;
            if (seen.Count > 2048) throw new ReadFailure("over_budget");
            if (!available.TryGetValue(asset, out var item) || !roots.TryGetValue(item.SourceId, out var root))
                throw new ReadFailure("not_available");
            if (!disk.Current(root) || !disk.Unchanged(root, item.File)) throw new ReadFailure("stale_snapshot");
            if (!FileKind(item.File.Key) || !ArchiveFiles.Key(item.File.Key) ||
                selected.Contains(asset) && !item.Entry) issues.Add("unsupported_file");
            var rights = Permission(session, asset);
            if (rights == null) issues.Add("copy_not_approved");
            string name = root.Id + "/" + item.File.Key;
            var needs = new HashSet<string>(StringComparer.Ordinal);
            void Add(StoredAsset dependency)
            {
                if (dependency.SourceId != root.Id) throw new ReadFailure("not_available");
                needs.Add(root.Id + "/" + dependency.File.Key);
                queued.Enqueue(dependency.Reference(session.LibraryId));
            }
            var observation = session.Catalog.Facts(item);
            if (observation?.Unreal is { } ue)
            {
                if (ue.Exported.Length == 0 || observation.Status != "matched") issues.Add("unsupported_file");
                var graph = await session.Relations.GraphAsync(asset, ct);
                if (graph.Truncated || graph.Stamp != view.Stamp) issues.Add("incomplete_dependencies");
                foreach (var edge in graph.Edges.Where(e => e.From == asset))
                {
                    if (edge.TargetKey is "/Script/Engine" or "/Script/CoreUObject") continue;
                    // Only the bound native route carries module requirements into the
                    // receiver's registry check. Ordinary archives remain conservative.
                    if (nativeReceiver && NativeSet.Module(edge.TargetKey) && ue.Hard.Contains(edge.TargetKey))continue;
                    if (edge.State == "resolved" && edge.To is { } id && available.TryGetValue(id, out var target)) Add(target);
                    else issues.Add("incomplete_dependencies");
                }
                var baseName = item.File.Key[..item.File.Key.LastIndexOf('.')];
                foreach (var related in new[] { ".uexp", ".ubulk", ".uptnl" })
                    if (keys.TryGetValue((root.Id, baseName + related), out var sidecar)) Add(sidecar);
            }
            else if (observation != null)
            {
                if (observation.Status is not ("ready" or "implicitScene")) issues.Add("incomplete_dependencies");
                foreach (var edge in observation.References)
                {
                    if (edge.Available && keys.TryGetValue((root.Id, edge.Key), out var target) &&
                        edge.Sha256 == target.File.Sha256 && edge.Bytes == target.File.Bytes) Add(target);
                    else issues.Add("incomplete_dependencies");
                }
            }
            else if (item.State != "sidecar") issues.Add("incomplete_dependencies");
            sources.Add(name, new(root, item.File));
            output.Add(new(asset, name, item.File.Bytes, item.File.Sha256, selected.Contains(asset), rights ?? "",
                needs.Order(StringComparer.Ordinal).ToArray()));
        }
        // Unparsed companion files, e.g. .uexp, are discovered without a hash.
        // Finalize the actual dependency closure before presenting a plan or issuing a ticket.
        var verified=await VerifySelectedAsync(session,view,seen.ToArray(),ct);
        if (verified.Stamp!=view.Stamp)
        {
            var actual=verified.Assets.ToDictionary(a=>a.Reference(session.LibraryId));
            for (int i=0;i<output.Count;i++)
            {
                var entry=output[i];
                var file=actual[entry.Asset].File;
                sources[entry.Name]=sources[entry.Name] with {File=file};
                output[i]=entry with {Sha256=file.Sha256};
            }
        }
        return (new(1, LibraryExchange.Token(), session.LibraryId, output.ToArray()),verified);
    }
}
