using SceneTrove.Kernel;

namespace SceneTrove.Modules.Relations.Contracts;

public sealed record Relocation(AssetReference Owner, string Role, string TargetKey, AssetReference Candidate);
public sealed record RepairFile(AssetReference Source, string Key, long Bytes, string Sha256);
public sealed record ReferenceCheck(string OwnerKey, string Role, string Key);
public sealed record RepairLayout(RepairFile[] Files, ReferenceCheck[] References, string[] Problems);
public sealed record RepairProof(string Area, string Directory, string Manifest);
public sealed record RepairBatch(string Operation, AssetReference Root, RepairFile[] Files,
    string Phase, RepairProof? Proof, string ScopeEpoch);
public sealed record RepairLocation(string State, string? Directory, bool Verified);

// Only this port touches the managed copy area. All file keys are validated relative keys.
// StageAsync must call verify with data re-read from the actual copies before releasing them.
public interface IRepairWorkspace
{
    string ManagedRoot { get; }
    Task<RepairProof> StageAsync(RepairBatch batch, IReadOnlyDictionary<string, byte[]> inputs,
        Func<IReadOnlyDictionary<string, byte[]>, CancellationToken, Task> verify,
        Func<CancellationToken, Task> authorize, CancellationToken ct);
    Task<RepairLocation> LocateAsync(RepairBatch batch, CancellationToken ct);
    Task MoveAsync(RepairBatch batch, string from, string to, Func<CancellationToken, Task> authorize, CancellationToken ct);
}
