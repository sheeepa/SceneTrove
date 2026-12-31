namespace SceneTrove.ApplicationContracts;

public sealed record IndexPolicy(bool Automatic, string Profile, bool Captions);
public sealed record IndexWork(string State,string? Operation,string? Problem,int Attempts,long Sequence,
    IndexPolicy Settings, ModelProgress? Progress);

public interface IBackgroundJobs
{
    Task<IndexWork> InspectAsync(CancellationToken ct);
    Task ConfigureAsync(IndexPolicy settings,CancellationToken ct);
    Task RebuildAsync(CancellationToken ct);
    Task PauseAsync(CancellationToken ct);
    Task ControlAsync(string action,IndexWork expected,CancellationToken ct);
    Task CancelAsync(CancellationToken ct);
    Task ResumeAsync(CancellationToken ct);
    Task AbandonScanAsync(string sourceId,string revision,CancellationToken ct);
}
