namespace SceneTrove.Contracts;

public sealed record AssetAttributes(string? Format,int? WidthMm,int? DepthMm,string? MainColor,
    string? Hex,string? ColorSource,string? ColorSpace,string? ColorVersion);
public sealed record AttributeRange(int? Min,int? Max,int Unknown);
public sealed record AttributeChoices(Dictionary<string,int> Formats,Dictionary<string,int> Colors,
    AttributeRange Width,AttributeRange Height,AttributeRange Depth,int UnknownColor,int UnknownFormat);

public sealed record Asset(string AssetId, string SourceId, string Rev, string Name, string Kind,
    int? HeightMm, string[] Reason, string Form = "unknown", int? Components = null, string ObjectKey = "", string? Variant = null, long? OfflineCheckedUtc=null,AssetAttributes? Attributes=null);
public sealed record MatchEvidence(string AssetId,int Rank,float Score,float? Document,float? Picture,
    float? Subject,float? Visual,float? Margin,bool Predicted);
public sealed record SearchEvidence(string Mode,int Screened,int Candidates,int Excluded,int Insufficient,
    int Refined,MatchEvidence[] Items,string? Reference=null,int Removed=0,
    int Suggestions=0,bool Folded=false,string? AlternateList=null);
public sealed record Page(string InstanceId, string ListId, string ScopeEpoch, string CatalogRev,
    int Offset, int Total, int Unknown, Asset[] Items, string? NextCursor, string Coverage = "NameOnly", string? IndexRev = null,int TooTall=0,SearchEvidence? Evidence=null,bool RefreshAvailable=false,AttributeChoices? Attributes=null);
public sealed record Detail(string InstanceId, Asset Item, string[] Evidence, string[] Actions);
public sealed record CoreState(string InstanceId, string ProfileId, string ScopeEpoch,
    string CatalogRev, string EventSeq, int SourceCount, int VisibleCount, int RecoveryCount);
public sealed record Change(string Seq, string Topic, string Revision);
public sealed record EventBatch(string InstanceId, string ThroughSeq, bool ResetRequired, Change[] Events);
public sealed record Search(string Name, string[] SourceIds, string? Kind = null, int? MaxHeightMm = null,
    bool ExcludeParts = false,bool Description = false,string? Folder = null,string[]? Ids = null, string? Collection = null,bool ObjectsOnly=false,bool HeightExclusive=false,
    string Mode="raw",string Without="",string[]? ExcludeIds=null,string? Reference=null,PackScope? Pack=null, PackScope[]? Packs=null,bool MatchRelativePath=true,
    int? MaxWidthMm=null,string? MainColor=null,string? FileFormat=null,string[]? InputPacks=null,bool IncludeColors=false,string? EditorSession=null);
public sealed record DirectoryNode(string SourceId,string Name,string? Folder,int Count,bool Children);
public sealed record DirectoryPage(string ScopeEpoch,string CatalogRev,DirectoryNode[] Nodes);
public sealed record ItemPosition(string ListId,int? Position);
public interface IPositions
{
    Task<ItemPosition> LocateAsync(string listId,string assetId,CancellationToken ct);
}
public interface IDirectories
{
    Task<DirectoryPage> FoldersAsync(string? sourceId,string? folder,bool objectsOnly,CancellationToken ct);
}
public sealed class CoreError(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
public interface IBrowse : ISession
{
    Task<Page> OpenAsync(Search search, CancellationToken ct);
    Task<Page> PageAsync(string list, int start, CancellationToken ct);
    Task<Detail> DetailAsync(string id, CancellationToken ct);
    Task<CoreState> StateAsync(CancellationToken ct);
    Task<EventBatch> EventsAsync(string after, CancellationToken ct);
}

public interface IImages
{
    Task<byte[]> ThumbnailAsync(Asset asset, CancellationToken ct);
}

// Read-only projection for the existing desktop. No connect, write or process methods.
public interface IWorkspaceReads : IImages
{
    Task<Page> OpenAsync(Search search, CancellationToken ct);
    Task<Page> PageAsync(string list, int start, CancellationToken ct);
    Task<Detail> DetailAsync(string id, CancellationToken ct);
    Task<CoreState> StateAsync(CancellationToken ct);
    Task<PackList> PacksAsync(CancellationToken ct);
    Task<SearchState> ReadSearchAsync(CancellationToken ct);
}
