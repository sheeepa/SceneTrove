namespace SceneTrove.Contracts;
public sealed record PeerKey(string AssetId,string Revision);
public sealed record RelatedAsset(Asset? Item,string Kind,string Role,bool Preferred,string Label);
public sealed record AssetHistory(string Revision,string? Bytes,string Status,string Format,string Reason,bool Known,bool SameMain,bool SameInputs);
public sealed record PlanUsage(string Title,bool Chosen,int Position,bool Changed);
public sealed record RelationshipView(LibraryStamp Stamp,Asset Root,string Work,RelatedAsset[] Items,AssetHistory[] History,PlanUsage[] Uses,bool Truncated,int Aliases,PeerKey? Undo);
public sealed record SimilarAsset(Asset Item,string Kind,string? Bytes,int? Distance,bool SameDependencies,bool Declined,bool Grouped);
public sealed record Similarities(LibraryStamp Stamp,SimilarAsset[] Items,int Scanned,int Skipped,bool Limited,int Duplicates,string CopyBytes,string ComparedBytes);
public interface IRelationships
{
    Task<RelationshipView> RelationsAsync(string id,CancellationToken ct);
    Task<Similarities> DuplicatesAsync(string id,CancellationToken ct);
    Task<Registered> DecideAsync(RelationshipView view,PeerKey peer,string action,string operation,CancellationToken ct);
}
