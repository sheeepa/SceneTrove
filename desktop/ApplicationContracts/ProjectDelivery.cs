using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public sealed record TargetDescription(string Id,string Session,string Host,string Version,string Label,string Destination,
    string Preset,bool Simulated,bool Compatible,string[] Mounts,string[] Plugins);
public sealed record ProjectChoice(string Host,string Version,string Label,string Destination,string Preset,
    string[]? Plugins=null);
public sealed record PreflightLine(AssetReference Asset,string Name,string Format,string Action,string Mapping,
    string[] Blockers,string[] Warnings,bool Selected,long Bytes,int Dependencies,int? Slots,int?[] Dimensions);
public sealed record ProjectPreview(string Ticket,TargetDescription Target,string Digest,PreflightLine[] Files,
    int NewFiles,int Reused,int Blocked,long Bytes,string[] Warnings,bool WholePack);
public sealed record ProjectProof(string Operation,string State,int Added,int Reused,int Blocked,int Unknown,bool Simulated);
public sealed record TrialReport(string Operation,string Project,string State,int Added,int Reused,int Removed,
    int Pending,int Retained,bool Simulated,string Kind,string? Prior);
public sealed record ReturnCandidate(AssetReference Source,string Name,string Role,string State,int Dependencies);
public sealed record ReturnReview(string Operation,string Target,ReturnCandidate[] Items,bool Simulated);
public sealed record TrialUndo(string Ticket,string Original,int Remove,int Keep,string[] Reasons);
public sealed record ApprovedProject(string Ticket,Func<CancellationToken,Task<ProjectProof>> Execute,bool Trial=false,
    string? HostAction=null,ApprovedOriginal? Original=null);
public sealed record ApprovedOriginal(string Action,Func<int?,CancellationToken,Task<OriginalResponse>> Read,Action Recheck);
public sealed record OriginalResponse(long Bytes,string Sha256,string? Location,byte[]? Body,int? Part,int? NextPart)
{
    public const int BlockSize=256*1024;
}
public sealed record HostOffer(string Ticket,string Action,string Target,string[] Files,long Bytes);
public sealed record HostEvidence(AssetReference Asset,string Operation,string Host,string Version,string Project,
    string ObjectName,string Format,string Action,long VerifiedUtc);
public interface IHostExchange
{
    Task<HostOffer> PrepareOriginalAsync(AssetReference[] selected,bool pathOnly,string client,CancellationToken ct);
    Task<HostOffer> PrepareExportAsync(AssetReference[] selected,string parent,bool dependencies,
        string? client,CancellationToken ct);
    Task<HostOffer> PrepareFilesAsync(AssetReference[] selected,string parent,string? client,CancellationToken ct);
    Task<HostOffer> InspectHostAsync(AssetReference[] selected,string report,string? client,CancellationToken ct);
    Task<ProjectProof> ConfirmAsync(string ticket,CancellationToken ct);
    HostEvidence[] Usage(AssetReference asset,CatalogStamp stamp);
}
public interface IProjectDelivery
{
    TargetDescription[] Targets();
    TargetDescription[] SavedTargets();
    TargetDescription Reconnect(string id);
    Task<TrialReport> SimulateAsync(string ticket,CancellationToken ct);
    Task<TrialReport[]> HistoryAsync(string session,CancellationToken ct);
    Task<TrialReport> ReconcileAsync(string session,string operation,CancellationToken ct);
    Task<ReturnReview> PreviewReturnAsync(string session,string operation,AssetReference[] selected,CancellationToken ct);
    Task<TrialUndo> PreviewUndoAsync(string session,string operation,CancellationToken ct);
    Task<TrialReport> UndoAsync(string ticket,CancellationToken ct);
    void ApproveSimulation(string ticket,string client);
    TargetDescription Connect(ProjectChoice project);
    void Disconnect(string session);
    Task<ProjectPreview> PreviewAsync(string session,AssetReference[] selection,bool wholePack,CancellationToken ct,string? client=null);
    string Describe(string ticket);
    Task<ProjectProof> RecordAsync(string ticket,CancellationToken ct);
}
