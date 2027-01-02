using SceneTrove.Kernel;
namespace SceneTrove.Modules.Catalog.Contracts;

public sealed record CatalogPack(PackKey Key, string Name, string SourceLabel, string Revision, int Selectable,long? OfflineCheckedUtc=null,string? Boundary=null);
public sealed record PackView(string ScopeEpoch, string CatalogRev, CatalogPack[] Items);
public sealed record CatalogItem(string AssetId, string SourceId, string Revision, string Name,
    string Kind, string Form, int? HeightMm, int? Components, string[]? MatchReasons=null,long? OfflineCheckedUtc=null,
    int? WidthMm=null,string? FileFormat=null,string? MainColor=null,string? Hex=null,string? ColorSource=null,
    string? ColorSpace=null,string? ColorVersion=null);
public sealed record ItemFacts(int? WidthMm, int? DepthMm, int? MaterialSlots,
    uint? Triangles, int? MissingReferences, string? Format);

public interface ICatalogReader
{
    Task<PackView> PacksAsync(CancellationToken ct);
    Task<string> ContainingAsync(string id, CancellationToken ct);
    Task<CatalogItem> DetailAsync(string id, CancellationToken ct);
    Task<ItemFacts?> FactsAsync(CatalogItem item, CancellationToken ct);
}
