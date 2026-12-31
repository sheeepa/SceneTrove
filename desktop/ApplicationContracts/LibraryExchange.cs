using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

// Desktop-only capability. A remote request supplies neither a path nor a grant.
public sealed record ApprovedComparison(string Client,string Library,
    Func<LibraryQuery,string?,int,CancellationToken,Task<LibraryResults>> Search,
    Func<CancellationToken,Task> Recheck,Action Revoke);
public sealed record ComparisonReview(LibraryOffer Offer,Func<string[],CancellationToken,Task<ApprovedComparison>> Approve);
public interface IComparisonAccess
{
    Task<ComparisonReview> ReviewAsync(string folder,string client,CancellationToken ct);
}

public sealed record LibraryPackOption(string Id, string Name, string Source);
public sealed record LibraryOffer(string Ticket, string LibraryId, string DisplayName, LibraryPackOption[] Packs);
public sealed record LibraryGrant(string Id, string LibraryId, string DisplayName, int Packs);
public sealed record LibraryHit(AssetReference Asset, string Library, string Pack, string Name,
    string Kind, int? HeightMm, string RelativePath, byte[]? Thumbnail = null,int Copies=1,string? Group=null,string? View=null,int? Rank=null,
    int? WidthMm=null,string? FileFormat=null,string? MainColor=null);
public sealed record LibraryQuery(string Text, string Mode = "name", string? Without = null,
    byte[]? ReferencePng = null, string? Kind = null, int? MaxHeightMm = null, bool ExcludeParts = false, bool Thumbnails = false,bool FoldCopies=false,
    int? MaxWidthMm=null,string? FileFormat=null,string? MainColor=null);
public sealed record LibraryResults(LibraryHit[] Items, string? Cursor, bool Partial, bool Refined, int Total, int Unknown,int RawTotal=0,string? FirstCursor=null);

public sealed record ArchiveMember(AssetReference Asset, string RelativePath, long Bytes, bool Selected, bool Allowed);
public sealed record ArchivePlan(string? Ticket, string Destination, ArchiveMember[] Files, long Bytes,
    string[] Problems, bool Restore);
public sealed record ArchiveReceipt(string Directory, int Files, long Bytes, string ManifestSha256, bool Restored);

public sealed record LinkReview(string Ticket, string SourceId, string Label, string Directory, int Files,
    int Favorites, int Scenes, bool Restore);

/// <summary>Read-only cross-library sessions. All modifications require the current desktop library.</summary>
public interface ILibraryExchange
{
    Task<LibraryOffer> InspectAsync(string folder, CancellationToken ct);
    Task<LibraryGrant> ApproveAsync(string ticket, string[] packIds, CancellationToken ct);
    void Revoke(string grantId);
    Task<LibraryResults> SearchAsync(string[] grantIds, string query, bool includeCurrent, string? cursor,
        int limit, CancellationToken ct);
    Task<LibraryResults> FindAsync(string[] grantIds, LibraryQuery query, bool includeCurrent, string? cursor,
        int limit, CancellationToken ct);
    Task<ArchivePlan> PreviewArchiveAsync(AssetReference[] assets, string parent, CancellationToken ct);
    Task<ArchivePlan> PreviewRestoreAsync(string archive, string parent, CancellationToken ct);
    Task<ArchiveReceipt> PublishAsync(string ticket, CancellationToken ct);
    Task<LinkReview> PreviewLinkAsync(string sourceId, bool restore, CancellationToken ct);
    Task ChangeLinkAsync(string ticket, CancellationToken ct);
}
