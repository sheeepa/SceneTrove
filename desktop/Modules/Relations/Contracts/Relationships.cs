using SceneTrove.Kernel;

namespace SceneTrove.Modules.Relations.Contracts;

public sealed record MatchFact(RelationFact File, string Evidence, bool? SameInputs, string? Link,
    bool Preferred, bool Declined);
public sealed record RevisionFact(RelationFact File, bool? SameMain, bool? SameInputs);
public sealed record RecoveryOption(RelationFact File, string Evidence, bool Allowed);
public sealed record DependencyEdge(AssetReference From, AssetReference? To, string Role, string TargetKey,
    string State, bool Cycle, RecoveryOption[] Candidates);
public sealed record DependencyView(RelationFact[] Nodes, DependencyEdge[] Edges, MatchFact[] Peers,
    RevisionFact[] History, RelationUse[] Uses, bool Truncated, AssetReference? UndoPeer, string[] Warnings);
public sealed record ChangeFact(string Field, string? Before, string? After, string State);
public sealed record VersionImpact(string Relationship, ChangeFact[] Changes, RelationFact[] Consumers,
    RelationUse[] Uses, string[] Warnings);
public sealed record ConfirmedRepresentations(AssetReference Primary,AssetReference Preferred,AssetReference[] Members);
public sealed record RegisteredDecision(string Document, bool Replayed);

public interface IRelationEngine
{
    ConfirmedRepresentations[] Groups(RelationSnapshot source,IReadOnlySet<AssetReference> visible);
    DependencyView Graph(RelationSnapshot source, AssetReference root, CancellationToken ct);
    MatchFact[] FindPeers(RelationSnapshot source, AssetReference root, string query, CancellationToken ct);
    VersionImpact Compare(RelationSnapshot source, AssetReference first, AssetReference second, CancellationToken ct);
    RegisteredDecision Decide(RelationSnapshot source, long version, string operation,
        AssetReference root, AssetReference other, string action,IReadOnlySet<PackKey>? allowed=null);
    RepairLayout Plan(RelationSnapshot source, AssetReference root, Relocation[] choices, CancellationToken ct);
    RepairBatch[] Batches(RelationSnapshot source);
    string Transition(RelationSnapshot source, RepairBatch next);
}
