namespace SceneTrove.Contracts;
public sealed record WorkflowPolicy(int Host,string Label,string Engine,string Units,string Axis,string Root,string Naming,
    string Variant,bool Number,string[] Allowed,string Master,string[] Params,uint MaxMm,uint MaxTriangles,uint MaxSlots,
    uint MaxEdge,string Normal,string Layout,string Exception,string[] Steps);
public sealed record WorkflowTemplate(string Id,string Revision,WorkflowPolicy Policy);
public sealed record WorkflowSettings(LibraryStamp Stamp,WorkflowTemplate[] Items);
public sealed record WorkshopInput(string AssetId,string Revision,string Stem,string Usage,bool Skip);
public sealed record WorkshopScope(LibraryStamp Stamp,string Preset,string Revision,string Scene,string SceneRevision,WorkshopInput[] Picks);
public sealed record QualityNote(string Severity,string Code,string Value);
public sealed record ProjectItem(Asset Asset,string Format,string Version,string Stem,
    uint? Width,uint? Height,uint? Depth,bool? Alpha,string Space,uint?[] XyzMm,uint? Triangles,uint? Slots,
    string Usage,string Origin,string? Parameter,string[] Materials,string[] Suggestions,FormatPart[] References,
    int Plans,bool VerifiedUse,int Links,bool Skip,QualityNote[] Issues);
public sealed record WorkshopAudit(LibraryStamp Stamp,string Preset,string Revision,string Master,bool ReadOnly,
    ProjectItem[] Items,int Blocked,int Unknown,int Skipped);
public sealed record SourceLane(int? Pick,string Channel);
public sealed record ChannelPack(string Stem,SourceLane[] Channels,bool Complementary,bool Resize,bool Linear);
public sealed record NormalChange(int Pick,string From,string To);
public sealed record CopyRequest(WorkshopScope Scope,string Label,bool Copies,ChannelPack? Masks,NormalChange? Normal);
public sealed record CopyFile(string Name,string Role,string Before,int Input,string Bytes,string Sha256,string OriginalSha256,
    string[] Needs,string Note);
public sealed record CopyPreview(string? Ticket,string Label,string Reason,CopyFile[] Files,int[] Skipped,string Bytes,
    string Before,string After,WorkshopAudit Audit);
public sealed record CopyRun(string Id,string Label,string Phase,string Created,string Touched,string Step,int Total,int Done,string Proof);
public sealed record CopyResponse(CopyRun Run);
public sealed record CopyReceipt(CopyRun Run,CopyFile[] Files,bool VerifiedScope);
public sealed record WorkshopHistory(CopyRun[] Items);
public interface IProduction
{
    Task<WorkflowSettings> PoliciesAsync(CancellationToken ct);
    Task<Registered> SavePolicyAsync(WorkflowTemplate template,CancellationToken ct);
    Task<WorkshopAudit> AuditAsync(WorkshopScope scope,CancellationToken ct);
    Task<CopyPreview> PreviewCopiesAsync(CopyRequest input,CancellationToken ct);
    Task<CopyPreview> ResumeCopiesAsync(string id,CancellationToken ct);
    Task<CopyResponse> AcceptCopiesAsync(string ticket,string id,CancellationToken ct);
    Task<CopyResponse> MoveCopiesAsync(CopyRun run,string action,CancellationToken ct);
    Task<WorkshopHistory> CopiesAsync(CancellationToken ct);
    Task<CopyReceipt> ReceiptAsync(string id,CancellationToken ct);
    string SaveMaterialPlan(string preview);
}
