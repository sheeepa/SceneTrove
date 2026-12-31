using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;
namespace SceneTrove.Modules.Catalog.Contracts;

public sealed record PackOverride(string Action, string Folder, string Value, string? Identity = null, string? TargetIdentity = null);
public sealed record PackSettings(long Version, PackOverride[] Rules, PackOverride[]? Previous, bool? WasWatched);
public sealed record ManagedPack(string Id, string SourceId, string Name, string Path, string Identity,
    long Generation, bool Hidden, bool Paused, string Reason, string Category, string? Pinned = null);
public sealed record StoredAsset(string Id, string SourceId, string PackId, long Revision, string Name,
    SourceFile File, string Kind, bool Entry, string? Thumbnail, int? HeightMm, string Form = "unknown",
    int? Components = null, string State = "pending", string? Signature = null)
{
    public AssetReference Reference(string libraryId) => new(libraryId, Id, Revision.ToString());
}
public sealed record Inventory(CatalogStamp Stamp, LinkedRoot[] Roots, ManagedPack[] Packs, StoredAsset[] Assets);
public sealed record Publication(ManagedPack[] Packs, StoredAsset[] Assets, string[] Changed,
    string[] Missing, bool ScopeChanged, bool AppendOnly=false);
public sealed record InspectionResult(StoredAsset Asset, FormatObservation Facts);
public sealed record VerifiedContent(StoredAsset Before, string Sha256);
public sealed record ScanLease(string Operation, string SourceId, long Revision, string State,
    long Step, int Seen, int Blocked, int Updated);

public interface IManagedCatalog
{
    Inventory Snapshot();
    PackSettings Settings(string sourceId);
    void SaveSettings(LinkedRoot root, PackSettings next, bool watch, CatalogStamp expected, string operation);
    StoredAsset[] Previous(string sourceId, bool includeMissing = false);
    ManagedPack[] PreviousPacks(string sourceId);
    StoredAsset[] History(string assetId);
    FormatObservation? Facts(StoredAsset asset);
    byte[] Thumbnail(string id);
    void PinCover(ManagedPack pack, StoredAsset? asset, CatalogStamp expected, string operation);
    ScanLease Begin(LinkedRoot root, string operation);
    ScanLease Checkpoint(ScanLease expected, SourceFile[] additions, int blocked, string state, Publication? visible=null);
    SourceFile[] Staged(ScanLease current);
    ScanLease Publish(ScanLease expected, Publication result);
    void ClassifyImages(CatalogStamp expected,string sourceId);
    void PublishFacts(CatalogStamp expected, InspectionResult[] batch, VerifiedContent[] verified);
}

public interface IAuthorizedInputs : IFormatInputs, IAsyncDisposable
{
    void Check();
}
public interface IInputFactory
{
    IAuthorizedInputs For(LinkedRoot root, IReadOnlyDictionary<string,SourceFile> files);
}
