namespace SceneTrove.Contracts;
public sealed record PackScope(string PackId,string Generation,string Name);
public sealed record PackLocation(string PackId);
public sealed record Pack(string SourceId,int Meshes,int Blueprints,int Images,string Revision,bool Pinned,
    string PackId,string Path,string Name,string Generation,string Layout,bool Review,int Total,Dictionary<string,int> Counts,string Category,bool Hidden,bool Paused,long? OfflineCheckedUtc=null)
{
    public int Selectable=>Meshes+Blueprints+Counts.GetValueOrDefault("model")+Counts.GetValueOrDefault("image");
    public PackScope Scope=>new(PackId,Generation,Name);
}
public sealed record PackList(string ScopeEpoch,string CatalogRev,Pack[] Items);
public sealed record Cover(string Origin,bool Stale,byte[] Pixels);
public sealed record PackRule(string Action,string Path,string Value);
public sealed record PackPanel(string SourceId,string Revision,string CatalogRev,bool Watch,bool CanUndo,
                              string[] Folders,PackRule[] Rules,string[] Missing);
public sealed record PackChange(string SourceId,string Revision,string CatalogRev,string Action,string Path,string Value);
public sealed record PackEffect(int Before,int After,int Affected,int Plans,bool Recheck);
public sealed record FolderChange(string? SourceId,string? Revision,string? Ticket,string? Reason);
public interface IPacks
{
    Task<FolderChange> CheckChangesAsync(CancellationToken ct);
    Task<ScanProgress> ScanChangesAsync(SourceItem source,string operation,string ticket,CancellationToken ct);
    Task<PackPanel> ManagePacksAsync(string source,CancellationToken ct);
    Task<PackEffect> ChangePacksAsync(PackChange change,string? op,CancellationToken ct);
    Task<PackLocation> ContainingAsync(string assetId,CancellationToken ct);
    Task<DirectoryPage> PackFoldersAsync(PackScope pack,string? sourceId,string? folder,bool objectsOnly,CancellationToken ct);
    Task<PackList> PacksAsync(CancellationToken ct);
    Task<Cover> CoverAsync(PackList snapshot,Pack item,CancellationToken ct);
    Task PinAsync(Pack item,Asset? asset,string operation,CancellationToken ct);
}
