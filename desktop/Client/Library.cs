using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class CoreHost : ILibrary,IMeasurements
{
    public Task<ChangedSource> SetUnitAsync(string assetId,string revision,string catalogRev,string unit,CancellationToken ct)=>
        Client.SetUnitAsync(assetId,revision,catalogRev,unit,ct);
    public Task<ChangedSource> SetSourceAsync(SourceItem item,bool enabled,string operation,CancellationToken ct) =>
        Client.SetSourceAsync(item,enabled,operation,ct);
    public Task<LocalBackup> BackupAsync(string operation,CancellationToken ct) => Client.BackupAsync(operation,ct);
    public Task<SourceHealth> HealthAsync(string id,CancellationToken ct)=>Client.HealthAsync(id,ct);
    public Task<Parsed> ParseAsync(string sourceId,string revision,CancellationToken ct) => Client.ParseAsync(sourceId,revision,ct);
    public Task<PackageInfo> PackageAsync(string assetId,CancellationToken ct) => Client.PackageAsync(assetId,ct);
    public Task<Enriched> EnrichAsync(string sourceId,string revision,CancellationToken ct) =>
        Client.EnrichAsync(sourceId,revision,ct);
    public Task<RootCheck> CheckAsync(string path,CancellationToken ct) => Client.CheckAsync(path,ct);
    public Task CancelAsync(string ticket,CancellationToken ct) => Client.CancelAsync(ticket,ct);
    public Task<Linked> LinkAsync(string ticket,CancellationToken ct) => Client.LinkAsync(ticket,ct);
    public Task<ScanProgress> StartScanAsync(SourceItem source,string operation,CancellationToken ct) =>
        Client.StartScanAsync(source,operation,ct);
    public Task<ScanProgress> AdvanceAsync(ScanProgress progress,bool pause,CancellationToken ct) =>
        Client.AdvanceAsync(progress,pause,ct);
    public Task<SourceList> SourcesAsync(CancellationToken ct) => Client.SourcesAsync(ct);
}
public sealed partial class CoreClient : ILibrary,IMeasurements
{
    public Task<ChangedSource> SetUnitAsync(string assetId,string revision,string catalogRev,string unit,CancellationToken ct)=>
        Send<ChangedSource>("sources/units",ct,_=>new {assetId,revision,catalogRev,unit},Guid.NewGuid().ToString("N"));
    public Task<ScanProgress> StartScanAsync(SourceItem source,string operation,CancellationToken ct) =>
        Send<ScanProgress>("sources/scan",ct,_=>new {source.SourceId,source.Revision},operation);
    public Task<ScanProgress> AdvanceAsync(ScanProgress progress,bool pause,CancellationToken ct) =>
        Send<ScanProgress>("sources/step",ct,_=>new {progress.Step,pause},progress.Operation);
    public Task<Enriched> EnrichAsync(string sourceId,string revision,CancellationToken ct) =>
        Send<Enriched>("sources/enrich",ct,_=>new{sourceId,revision},Guid.NewGuid().ToString("N"));
    public Task<ChangedSource> SetSourceAsync(SourceItem item,bool enabled,string operation,CancellationToken ct) =>
        Send<ChangedSource>(enabled?"sources/reconnect":"sources/disconnect",ct,_=>new {item.SourceId,item.Revision},operation);
    public Task<LocalBackup> BackupAsync(string operation,CancellationToken ct) =>
        Send<LocalBackup>("sources/backup",ct,_=>new {},operation);
    public Task<Parsed> ParseAsync(string sourceId,string revision,CancellationToken ct) =>
        Send<Parsed>("sources/parse",ct,_=>new{sourceId,revision},Guid.NewGuid().ToString("N"));
    public Task<PackageInfo> PackageAsync(string assetId,CancellationToken ct) =>
        Send<PackageInfo>($"assets/{Uri.EscapeDataString(assetId)}/package",ct);
    public Task<SourceHealth> HealthAsync(string id,CancellationToken ct)=>
        Send<SourceHealth>($"sources/{Uri.EscapeDataString(id)}/health",ct);
    sealed record Cancellation(bool Cancelled);
    public Task<RootCheck> CheckAsync(string path,CancellationToken ct) =>
        Send<RootCheck>("sources/check",ct,_=>new {path});
    public Task CancelAsync(string ticket,CancellationToken ct) =>
        Send<Cancellation>("sources/cancel",ct,_=>new {ticket});
    public Task<Linked> LinkAsync(string ticket,CancellationToken ct) =>
        Send<Linked>("sources/confirm",ct,_=>new {ticket},ticket);
    public Task<SourceList> SourcesAsync(CancellationToken ct) => Send<SourceList>("sources",ct);
}
