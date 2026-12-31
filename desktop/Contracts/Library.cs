namespace SceneTrove.Contracts;

public sealed record RootCheck(string Ticket,string Name,string Layout,int Nested,int Ignored,int Descriptors,
    int Loose,string Relation,string Revision,string? RelatedSource=null);
public sealed record Linked(string SourceId);
public sealed record SourceItem(string SourceId,string Name,string State,string Layout,string Revision,string Phase,string Parent,
    int Seen=0,int Files=0,int PendingPackages=0,int PendingPreviews=0,int PackCount=0,int Selectable=0)
{
    public bool NeedsDetails=>State=="active" && Phase=="complete" && (PendingPackages>0 || PendingPreviews>0);
    public bool CanContinue=>State=="active" && (Phase is "paused" or "ready" or "failed" || NeedsDetails);
}
public sealed record SourceList(string CatalogRev,SourceItem[] Items);

public sealed record ScanProgress(string Operation,string SourceId,string Revision,string Step,int Seen,int Updated,int Blocked,string Phase);
public sealed record Enriched(int Completed,int Images);
public sealed record ChangedSource(bool Changed);
public sealed record LocalBackup(string Folder,string Bytes);
public sealed record Parsed(int Completed,int Previews=0,int Images=0);
public sealed record FormatPart(string Role,string Label);
public sealed record ReferenceInfo(string Role,string Key,bool Available);
public sealed record Representation(string Format,string Version,string Unit,string Basis,int? Width,int? Height,
    int? Depth,bool? Alpha,string Space,ReferenceInfo[] References,FormatPart[] Parts);
public sealed record PackageInfo(string Revision,string Status,string Mount,string Candidate,string Raw,string Registered,
    string Exported,string Engine,int Ue4,int Ue5,int Names,int Imports,int Exports,int Registrations,
    string[] Hard,string[] Soft,int Components,bool Scripted,Dictionary<string,string> Tags,string[] Meshes,int?[] XyzMm,uint? Triangles,uint? Slots,uint? Lods,Representation? Representation=null);
public sealed record HealthGroup(string Engine,string Kind,int Files,int Previews,int Selectable);
public sealed record SourceHealth(string SourceId,string ScopeEpoch,string CatalogRev,int Discovered,int Visible,int Matched,
    int Previews,int Selectable,int Unknown,int LevelOwned,int Stale,int Absent,int Skipped,int Conflict,
    int UncertainMount,int Pending,int Unresolved,HealthGroup[] Groups,Dictionary<string,int> Reasons);
public interface IMeasurements
{
    Task<ChangedSource> SetUnitAsync(string assetId,string revision,string catalogRev,string unit,CancellationToken ct);
}
public interface ILibrary
{
    Task<ChangedSource> SetSourceAsync(SourceItem item,bool enabled,string operation,CancellationToken ct);
    Task<LocalBackup> BackupAsync(string operation,CancellationToken ct);
    Task<SourceHealth> HealthAsync(string id,CancellationToken ct);
    Task<Parsed> ParseAsync(string sourceId,string revision,CancellationToken ct);
    Task<PackageInfo> PackageAsync(string assetId,CancellationToken ct);
    Task<Enriched> EnrichAsync(string sourceId,string revision,CancellationToken ct);
    Task<RootCheck> CheckAsync(string path,CancellationToken ct);
    Task CancelAsync(string ticket,CancellationToken ct);
    Task<Linked> LinkAsync(string ticket,CancellationToken ct);
    Task<SourceList> SourcesAsync(CancellationToken ct);
    Task<ScanProgress> StartScanAsync(SourceItem source,string operation,CancellationToken ct);
    Task<ScanProgress> AdvanceAsync(ScanProgress progress,bool pause,CancellationToken ct);
    // Explicit user-facing discovery. Import and migration can keep staging private until reconciliation.
    Task<ScanProgress> PublishNextAsync(ScanProgress progress,bool pause,CancellationToken ct) =>
        AdvanceAsync(progress,pause,ct);
}
