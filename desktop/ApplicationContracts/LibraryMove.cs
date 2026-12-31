using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public sealed record MoveSummary(string LibraryId,string CatalogRevision,int Sources,int Offline,
    long Omitted,long SnapshotBytes);
public sealed record MovePlan(ArchivePlan Archive,MoveSummary Summary);
public sealed record MoveReview(string ZipSha256,MoveSummary Summary,int Included,long ExpandedBytes,string Destination);
public sealed record MoveResult(string LibraryFolder,string FilesFolder,int Included,long Omitted);

// Access to a pack does not authorize a library snapshot. This action needs the full
// local library scope, a separately approved destination and a frozen selection.
public sealed record ApprovedMove(string PlanId,Func<CancellationToken,Task> Execute);

public interface ILibraryMove
{
    Task<MovePlan> PreviewMoveAsync(AssetReference[] assets,string parent,CancellationToken ct,string? clientCode=null);
    Task<ArchiveReceipt> CreateMoveAsync(string ticket,CancellationToken ct);
}
