using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public sealed record TransferItem(string Key, long Bytes, string Sha256, bool Selected, bool Duplicate,
    bool SameName, AssetReference? NeedsRights = null);
public sealed record TransferPlan(string? Ticket, string Target, TransferItem[] Files, long Bytes,
    string[] Problems, bool Intake, bool Dependencies, int Skipped = 0);
public sealed record TransferReceipt(string Operation, string Directory, int Files, long Bytes, string? SourceId);
public sealed record TransferHistory(string Operation, string Target, string Step, int Files, long Bytes, bool Intake);

// Only the trusted desktop can request a local file offer. Never serialized into AI or Bridge responses.
public interface IOriginalFiles : IDisposable
{
    string[] Names { get; }
    void Recheck();
}

public interface IFileTransfer
{
    Task<TransferPlan> CollectAsync(string[] chosen, string parent, string? folder, CancellationToken ct);
    Task<TransferPlan> ExportAsync(AssetReference[] selection, bool dependencies, string parent, string? folder, CancellationToken ct);
    Task<TransferReceipt> CommitAsync(string ticket, CancellationToken ct);
    Task<TransferHistory[]> HistoryAsync(CancellationToken ct);
    Task<TransferReceipt> ReconcileAsync(string operation, string parent, CancellationToken ct);
    Task<IOriginalFiles> OriginalsAsync(AssetReference[] selection, bool locateOnly, CancellationToken ct);
}
