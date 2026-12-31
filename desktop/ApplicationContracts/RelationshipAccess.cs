using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public sealed record RelationNode(AssetReference Asset, string Name, string RelativePath, string Kind, string Format,
    string PackId, bool Online, bool CanCopy, string? Origin = null);
public sealed record RepairCandidate(RelationNode File, string Evidence, bool Allowed);
public sealed record RelationEdge(AssetReference From, AssetReference? To, string Role, string TargetKey, string State,
    bool Cycle, RepairCandidate[] Candidates);
public sealed record RelationPeer(RelationNode File, string Evidence, bool? SameInputs, string? Link,
    bool Preferred, bool Declined);
public sealed record RelationRevision(AssetReference Asset, bool Current, string Format, long? Bytes,
    bool? SameMain, bool? SameInputs);
public sealed record RelationUsage(AssetReference Asset, string Key, string Kind, string Label, bool Verified, bool Chosen = true);

public sealed record RelationGraph(CatalogStamp Stamp, long Version, AssetReference Root,
    RelationNode[] Nodes, RelationEdge[] Edges, RelationPeer[] Peers, RelationRevision[] History,
    RelationUsage[] Uses, bool Truncated, AssetReference? UndoPeer, string[] Warnings);

public sealed record VersionDifference(string Field, string? Before, string? After, string State);
public sealed record ReplacementImpact(AssetReference Original, AssetReference Candidate, string Relationship,
    VersionDifference[] Changes, RelationNode[] Consumers, RelationUsage[] Uses, string[] Warnings);

public sealed record RepairChoice(AssetReference Owner, string Role, string TargetKey, AssetReference Candidate);
public sealed record RepairOutput(AssetReference Source, string DestinationKey, long Bytes, string Sha256);
public sealed record RepairPreview(string? Operation, AssetReference Root, RepairOutput[] Files, long Bytes,
    DateTimeOffset ExpiresAt, string[] Problems);
public sealed record RepairReceipt(string Operation, AssetReference Root, string State, string? Directory,
    RepairOutput[] Files, bool Verified);

public sealed record FileReference(AssetReference Asset,string Pack,string Name,string Kind,string Format,string Role,int Depth);
public sealed record SharedReference(FileReference File,FileReference[] Consumers);
public sealed record ReferenceSummary(FileReference[] Inputs,FileReference[] Consumers,SharedReference[] Shared,
    FileReference[] Representations,bool Partial);

public interface IReferenceReview
{
    Task<ReferenceSummary> ReferencesAsync(AssetReference root,CatalogStamp stamp,IReadOnlySet<PackKey>? allowed,
        CancellationToken ct);
}

/// <summary>All references include the library and the exact reviewed revision.</summary>
public interface IRelationshipAccess
{
    Task<RelationGraph> GraphAsync(AssetReference root, CancellationToken ct);
    Task<RelationPeer[]> FindPeersAsync(AssetReference root, string query, CancellationToken ct);
    Task<ReplacementImpact> CompareAsync(AssetReference original, AssetReference candidate, CancellationToken ct);
    // version, representation, same, derived, prefer, decline, detach or undo
    Task<long> DecideAsync(RelationGraph current, AssetReference peer, string action, string operation,
        CancellationToken ct);

    Task<RepairPreview> PreviewRepairAsync(AssetReference root, RepairChoice[] choices, CancellationToken ct);
    Task<RepairReceipt> PublishRepairAsync(string operation, CancellationToken ct);
    Task<RepairReceipt[]> RepairHistoryAsync(CancellationToken ct);
    Task<RepairReceipt> MoveRepairAsync(string operation, bool restore, CancellationToken ct);
}
