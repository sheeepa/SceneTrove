using SceneTrove.Kernel;

namespace SceneTrove.Modules.Relations.Contracts;

// Keys are slash-separated within the source. TargetKey is normalized relative to that source.
// UE keys retain their mount (e.g. /Game/...). Unavailable or restricted nodes must not be projected.
public sealed record DependencyFact(string Role, string TargetKey, AssetReference? Target,
    string State, string? ExpectedSha256 = null);

public sealed record RelationFact(AssetReference Asset, string SourceId, string PackId, string RelativePath,
    string Name, string Kind, string Format, string? Sha256, long? Bytes, DependencyFact[] Dependencies,
    int? WidthMm = null, int? DepthMm = null, int? HeightMm = null, int? MaterialSlots = null,
    string[]? SlotNames = null, bool Online = true, bool CanCopy = false, bool Current = true,
    bool Truncated = false, string? Mount = null, string? PreviewHash = null,
    DependencyFact[]? ObservedInputs = null, string? Origin = null, string? PackageKey = null);

// Scene entries and actual host receipts remain distinct. No inferred use of a host is accepted as verified.
public sealed record RelationUse(AssetReference Asset, string Key, string Kind, string Label, bool Verified, bool Chosen = true);
public sealed record RelationSnapshot(CatalogStamp Stamp, RelationFact[] Items, RelationUse[] Uses,
    long Version, string? Decisions, bool Truncated = false,PackKey[]? Packs=null);

public interface IRelationSource
{
    Task<RelationSnapshot> ReadAsync(CatalogStamp stamp, CancellationToken ct);
    Task<byte[]> ReadBytesAsync(CatalogStamp stamp, AssetReference asset, int maximum, CancellationToken ct);
    // Must recheck that no library source or known usage intersects this managed area.
    Task<bool> RepairAreaAvailableAsync(CatalogStamp stamp, string managedRoot, CancellationToken ct);
    Task<long> CommitAsync(CatalogStamp stamp, long expectedVersion, string operation, string document,
        CancellationToken ct);
}
