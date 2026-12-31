namespace SceneTrove.Contracts;

public sealed record ImportPlan(
    string PlanId,string PlanRev,string Seal,string TargetId,string TargetIdentity,string SceneId,
    string Scope,string Catalog,string[] Approved,string Status,string[] Issues,string[] Needs,
    PackageFacts[] Ledger,string Bytes,int Files,int Reused,int Additions,string Shared,string Peak,string? Runtime,int EngineFiles,string[]? Modules,string? LoadProof=null,int DynamicEntries=0,int CompileWarnings=0);

public sealed record Rehearsal(string TargetId,string Hash,string Descriptor,string Identity,string Seal);
public sealed record EngineResult(string Seal,string Proof,int Count,int Meshes,int Slots,int Blueprints,
    int Components,int MeshComponents,int BoundMeshes,int GraphTemplates,int ScriptFunctions,int CompileWarnings,int DynamicEntries,int SkeletonLinks);

public interface IShipment
{
    Task<Rehearsal> RehearseAsync(ImportPlan plan,string operation,CancellationToken ct);
    Task<EngineResult> VerifyAsync(Rehearsal test,EditorPair peer,CancellationToken ct);
    Task<ImportPlan> PlanAsync(string targetId,string sceneId,string revision,CancellationToken ct);
}
