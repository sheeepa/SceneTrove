using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public sealed record NumericRule(string Field, uint Low, uint High, bool Required);
public sealed record NumericReading(string Field, uint? Value, uint Low, uint High, string Status);

public interface INumericChecks
{
    NumericReading[] Check(NumericRule[] rules, IReadOnlyDictionary<string, uint?> measurements);
    NumericReading[] Verify(NumericRule[] rules, NumericReading[] previous, bool useManaged = true);
}

public enum UserFieldKind { Text, Choice, Number }
public sealed record UserField(string Name, UserFieldKind Kind, string? Text = null,
    decimal? Number = null, string? Unit = null, string[]? Choices = null);
public sealed record TagAlias(string Tag, string Alias);

/// <summary>
/// Null leaves a field alone. Empty text clears a scalar, Rating=0 clears a score.
/// Tags and custom fields have explicit additions/removals to avoid replacing unrelated values.
/// </summary>
public sealed record MetadataPatch(string[]? AddTags = null, string[]? RemoveTags = null,
    TagAlias[]? Aliases = null, string[]? RemoveAliases = null, string? Color = null, int? Rating = null,
    string? Note = null, UserField[]? Fields = null, string[]? RemoveFields = null,
    string? Title = null, string? Category = null, string? Description = null);

public enum SuggestionState { Pending, Accepted, Rejected }
public sealed record SuggestionInput(AssetReference Asset, string Id, string Model,
    string? Title = null, string? Category = null, string? Description = null, string[]? Tags = null);
public sealed record SuggestionDecision(AssetReference Asset, string Id, bool Accept);
public sealed record AssetSuggestion(SuggestionInput Input, SuggestionState State);
public sealed record AssetNotes(AssetReference Asset, string[] Tags, TagAlias[] Aliases,
    string? Color, int? Rating, string? Note, UserField[] Fields, string? Title, string? Category,
    string? Description, AssetSuggestion[] Suggestions, string[]? ManualFields = null);
public sealed record MetadataDifference(AssetNotes Before, AssetNotes After);
public sealed record EditPreview(string Operation, long Version, MetadataDifference[] Changes);
public sealed record OrganizationView(long Version, long CollectionVersion, AssetNotes[] Items,
    SmartCollection[] Collections, bool CanUndo);

/// <summary>All, Any and Not have children. Custom comparisons use Field. Physical lengths require Unit.</summary>
public enum ConditionOp
{
    All, Any, Not, NameContains, KindEquals, FormEquals, Tag, ColorEquals, CategoryEquals, NoteContains,
    RatingAtLeast, WidthAtMost, DepthAtMost, HeightAtMost, TrianglesAtMost, SlotsAtLeast, MissingReferencesAtMost,
    FieldEquals, FieldAtMost, FieldAtLeast, Favorite, LicenseVerified, Whole, VisualExclusion,
    WidthAtLeast, DepthAtLeast, HeightAtLeast, TrianglesAtLeast, SlotsAtMost, RatingAtMost, MissingReferencesAtLeast, CategoryUnder
}

public sealed record AssetCondition(ConditionOp Op, string? Value = null, decimal? Number = null,
    string? Unit = null, string? Field = null, AssetCondition[]? Children = null);

/// <summary>A null pack set means this entire library. An empty set or a missing pack never broadens scope.</summary>
public sealed record SmartCollection(string Id, string Name, AssetCondition Filter, string[]? PackIds = null);
public enum EvidenceDecision { Match, NeedsReview, Excluded, Alternative, Stale }
public sealed record OrganizationHit(AssetReference Asset, string Name, string Kind, string Form,
    int? WidthMm, int? DepthMm, int? HeightMm, uint? Triangles, int? MaterialSlots, int? MissingReferences,
    EvidenceDecision Decision, string[] Reasons);
public sealed record CollectionEvaluation(CatalogStamp Stamp, long Version, OrganizationHit[] Rows);

public sealed record OrganizationExtras(bool? Favorite, bool? LicenseVerified);
public interface IOrganizationExtras
{
    Task<OrganizationExtras> ReadExtrasAsync(AssetReference asset, CancellationToken ct);
}

/// <summary>Desktop only. The MCP process never receives this interface. Re-read after any successful edit.</summary>
public interface IOrganization
{
    Task<OrganizationView> ReadAsync(AssetReference[] assets, CancellationToken ct);
    Task<EditPreview> PreviewAsync(AssetReference[] assets, MetadataPatch patch, long expectedVersion, CancellationToken ct);
    Task<long> ApplyAsync(string operation, CancellationToken ct);
    Task<long> UndoAsync(long expectedVersion, string operation, CancellationToken ct);
    Task<long> SuggestAsync(SuggestionInput[] suggestions, long expectedVersion, string operation, CancellationToken ct);
    Task<long> AnalyzeAsync(IModelCenter models, AssetReference[] assets, long expectedVersion, string operation,
        CancellationToken ct);
    Task<EditPreview> PreviewDecisionAsync(SuggestionDecision[] decisions, long expectedVersion, CancellationToken ct);
    Task<long> SaveCollectionAsync(SmartCollection collection, long expectedVersion, string operation, CancellationToken ct);
    Task<long> DeleteCollectionAsync(string id, long expectedVersion, string operation, CancellationToken ct);
    Task<CollectionEvaluation> EvaluateAsync(SmartCollection collection, CancellationToken ct);
    Task<CollectionEvaluation> ReviewAsync(AssetReference[] assets, AssetCondition filter, CancellationToken ct);
}
