using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Models.Contracts;
namespace SceneTrove.Modules.Search.Contracts;

public sealed record VectorScope(string LibraryId, string Epoch, string Catalog)
{
    public static VectorScope From(CatalogStamp stamp) => new(stamp.LibraryId, stamp.ScopeEpoch, stamp.CatalogRev);
}
public sealed record VectorGeneration(string Id, VectorScope Scope, string ProfileId,
    string Space, string? CaptionSpace, int Eligible, int Documents, int Pictures);
public sealed record VectorState(string Epoch, VectorGeneration? Active, VectorGeneration? Previous, VectorGeneration? Pending);
public sealed record IndexedAngle(int Orbit, string Key);
public sealed record IndexedEvidence(string? ConfirmedName, string? Primary, IndexedAngle[] Angles,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Terms = null);
public sealed record ViewInput(int Orbit, byte[] Png);
public sealed record VectorEntry(string AssetId, string Revision, string DocumentKey, string? ImageKey,
    string? CaptionKey, string Subject,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    IndexedEvidence? Evidence = null);
public sealed record VectorData(VectorEntry Entry, float[] Document, float[]? Picture);
public sealed record VectorInput(CatalogItem Item, ItemFacts? Facts, byte[] Png, string? ConfirmedName = null, ViewInput[]? Views = null,
    string? Terms = null);
public sealed record VectorReference(string Mode, float[] Image, float[]? Combined, int Encoded, string Space, string Epoch);
public sealed record VectorRequest(string Query, string? Without, bool Deep, string? SimilarId,
    byte[]? Reference, int Limit, VectorReference? Prepared = null, bool FuseRanks = false);
public sealed record TextCandidate(string Id, string Fields);
public interface ITextRecall
{
    IReadOnlyDictionary<string,double> Recall(string query, TextCandidate[] entries, CancellationToken ct);
}
public sealed record FusionEvidence(string Id, int? SemanticRank, int? DocumentRank, int? PictureRank,
    int? ReferenceRank, int? TextRank, double Total, int? FusedRank, int? DisplayRank);
public sealed record RankedItem(CatalogItem Item, float Score, float? Document, float? Picture,
    float? Subject, float? Margin, bool Predicted, int Rank, string Group, string? View);
public sealed record RankingResult(string Generation, RankedItem[] Items, int Screened, int Excluded, int Insufficient,
    bool Partial, bool Refined, FusionEvidence[]? Fusion = null);

public interface IVectorReader : IDisposable
{
    VectorState Inspect();
    IEnumerable<VectorData> Rows(string id, IReadOnlyDictionary<string,CatalogItem> allowed, CancellationToken ct);
    float[]? LoadVector(string key);
}

public sealed record SearchPartition(CatalogStamp Stamp, CatalogItem[] Items, IVectorReader? External);
public interface IVectorStore : IVectorReader
{
    // Reuse a pending generation only with exactly matching identity and input revisions.
    VectorGeneration Start(VectorScope scope, ModelSpace profile, bool captions, int eligible);
    void Stage(string id, int ordinal, VectorEntry entry);
    void Publish(string id, string expectedEpoch, CancellationToken ct);
    void Rollback(string previous, string expectedEpoch, CancellationToken ct);
    void SaveVector(string key, float[] values);
    Analysis? LoadAnalysis(string key);
    void SaveAnalysis(string key, Analysis value);
}

public interface IVectorSearch : IDisposable
{
    VectorState Inspect();
    bool Available(VectorGeneration generation, CatalogStamp stamp);
    Task BuildAsync(CatalogStamp stamp, ModelSpace profile, bool captions, CatalogItem[] items,
        Func<CatalogItem,CancellationToken,Task<VectorInput>> input, Func<CancellationToken,Task> recheck,
        Action<string,long,long> report, CancellationToken ct);
    Task RollbackAsync(CatalogStamp stamp, Func<CancellationToken,Task> recheck, CancellationToken ct);
    Task<RankingResult> QueryAsync(CatalogStamp stamp, CatalogItem[] items, VectorRequest request, CancellationToken ct);
    string AcrossGeneration(SearchPartition[] partitions, CancellationToken ct);
    Task<RankingResult> AcrossAsync(SearchPartition[] partitions, VectorRequest request, CancellationToken ct);
    Task<Analysis> DescribeAsync(byte[] png, CancellationToken ct);
    Task<VectorReference> PrepareAsync(CatalogStamp stamp, CatalogItem? source, byte[]? png, string mode,
        string modifier, CancellationToken ct);
    Analysis? Cached(CatalogStamp stamp, CatalogItem item, CancellationToken ct);
}
