namespace SceneTrove.Contracts;

public sealed record ImportIntent(string Action,string TargetId,string SceneId,string Revision,string Seal,string? Original=null,string? LoadProof=null);
public sealed record Confirmation(string Operation,string Ticket,string Seal,int ExpiresIn);
public sealed record ImportProgress(string Operation,string Phase,int Done,int Total);
public sealed record ImportRecord(string Operation,string RunId,string Seal,string State,string? TargetId=null,
    string? SceneId=null,string? Revision=null,int Files=0,string? Bytes=null,int Reused=0,string[]? Items=null);
public sealed record ImportList(ImportRecord[] Items);
public sealed record CancelImport(bool Cancelled);
public interface IImports
{
    Task<Confirmation> ArmAsync(ImportIntent intent,string operation,CancellationToken ct);
    Task<ImportRecord> SubmitAsync(ImportIntent intent,Confirmation ticket,CancellationToken ct);
    Task<ImportProgress> ImportProgressAsync(CancellationToken ct);
    Task<ImportList> HistoryAsync(CancellationToken ct);
    Task<ImportRecord> ImportStatusAsync(string operation,CancellationToken ct);
    Task<CancelImport> CancelImportAsync(string operation,CancellationToken ct);
}

public sealed record LoadedBatch(string Operation,string Proof,int Count,int Meshes,int Slots,int Blueprints,int CaseChanges,
    int Components,int MeshComponents,int BoundMeshes,int GraphTemplates,int ScriptFunctions,int CompileWarnings,int DynamicEntries,int SkeletonLinks);
public sealed record LocatedBatch(string Operation,string Proof,string[] Selected);
public interface IBatchObserver
{
    Task<LoadedBatch> ObserveAsync(string operation,EditorPair peer,CancellationToken ct);
    Task<LocatedBatch> LocateAsync(LoadedBatch verified,EditorPair peer,CancellationToken ct);
}
