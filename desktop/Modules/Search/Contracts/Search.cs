using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
namespace SceneTrove.Modules.Search.Contracts;

public sealed record SearchVersion(string? Index, bool Partial, bool Running);
public sealed record SearchRequest(string Query, string Mode, PackKey[] Packs, string? Kind,
    int? MaxHeightMm, string? Without,int? MaxWidthMm=null,string? MainColor=null,string? FileFormat=null,
    string[]? InputPacks=null,bool IncludeColors=false,AssetReference? SimilarTo=null,byte[]? ReferenceImage=null,string[]? ProjectItems=null);
public sealed record FilterRange(int? Min,int? Max,int Unknown);
public sealed record FilterChoices(Dictionary<string,int> Formats,Dictionary<string,int> Colors,
    FilterRange Width,FilterRange Height,FilterRange Depth,int UnknownColor,int UnknownFormat);
public sealed record ResultPage(string Instance, string Scope, string Catalog, string List, int Offset,
    int Total, int Unknown, string Coverage, string? Index, string? Mode, CatalogItem[] Items,bool RefreshAvailable=false,FilterChoices? Facets=null);
public interface ISearchReader
{
    Task<SearchVersion> IndexAsync(CancellationToken ct);
    Task<ResultPage> OpenAsync(SearchRequest request, CancellationToken ct);
    Task<ResultPage> PageAsync(string list, int offset, CancellationToken ct);
}
