using SceneTrove.Kernel;
namespace SceneTrove.ApplicationContracts;

// A trusted desktop first presents a local selection, then approves that exact ticket.
// No operation here can be reached by the read-only MCP protocol.
public sealed record ModelComponent(string Role, string State, bool Enabled, long Bytes);
public sealed record ModelProfile(string Id, string Name, string Revision, string Source, string License);
public sealed record ModelIndexInfo(string Generation, string ProfileId, bool Captions, int Documents,
    int Pictures, int Eligible, bool Current, bool PreviousEncoding = false);
public sealed record ModelStatus(ModelComponent[] Components, ModelProfile[] Profiles,
    ModelIndexInfo? Active, ModelIndexInfo? Previous, ModelIndexInfo? Pending, bool Running,
    string? ActiveRevision = null);
public sealed record ModelImport(string Ticket, string Role, string Name, string Revision,
    string Source, string License, long Bytes);
public sealed record ModelProgress(string Step, long Done, long Total);
public sealed record ModelQuery(string Text, string[]? PackIds = null, string? Kind = null,
    int? MaxHeightMm = null, string? Without = null, bool Deep = false, AssetReference? SimilarTo = null,
    byte[]? ReferencePng = null, bool ExcludeParts = false, int Limit = 60, AssetReference[]? Exclude = null,
    AssetReference[]? Include = null, string? ReferenceToken = null);
public sealed record ModelMatch(AssetReference Asset, string SourceId, string Name, string Kind,
    string Form, int? HeightMm, float Score, float? Document, float? Picture, float? Subject,
    float? Margin, bool Predicted, int Rank = 0, string Group = "related", string? View = null)
{
    public string[] Reasons() => [Group, .. Document.HasValue ? new[] {Predicted ? "semantic_caption" : "semantic_text"} : Array.Empty<string>(),
        .. Picture.HasValue ? new[] {View ?? "indexed_preview"} : Array.Empty<string>(),
        .. Subject.HasValue ? new[] {"subject_review"} : Array.Empty<string>()];
}
public sealed record ModelResults(string Generation, string Mode, ModelMatch[] Matches, int Eligible,
    int Screened, int Excluded, int Insufficient, int Unknown, bool Partial, bool Refined);
public sealed record ModelSuggestion(AssetReference Asset, string Model, string Category, string Part,
    string Colors, string Materials, string Wear, string Structure, string Style);
public sealed record ModelPicture(string Token, string Mode, CatalogStamp Stamp, string Generation, int Encoded, bool Reused);

public interface IModelReferences
{
    Task<ModelPicture> PrepareAsync(AssetReference? source, byte[]? png, string mode, string modifier, CancellationToken ct);
    Task<bool> IsCurrentAsync(string token, CancellationToken ct);
    bool Release(string token);
    Task<ModelSuggestion?> CachedAsync(AssetReference asset, CancellationToken ct);
}

public sealed record EditorReview(bool Enabled,Func<CancellationToken,Task> Confirm);

public interface IInteractiveCpu
{
    bool EditorAllowed {get;}
    Task<EditorReview> ReviewEditorAsync(bool enabled,CancellationToken ct);
}

public interface IModelResidency
{
    Task ReleaseIdleAsync(CancellationToken ct);
}

public interface IModelCenter : IAsyncDisposable
{
    Task<ModelStatus> StatusAsync(CancellationToken ct);
    Task<ModelImport> InspectAsync(string path, CancellationToken ct);
    Task ImportAsync(string ticket, IProgress<ModelProgress>? progress, CancellationToken ct);
    Task EnableAsync(string role, bool enabled, IProgress<ModelProgress>? progress, CancellationToken ct);
    Task BuildAsync(string profileId, bool captions, IProgress<ModelProgress>? progress, CancellationToken ct);
    Task RollbackAsync(CancellationToken ct);
    Task<ModelResults> QueryAsync(ModelQuery query, CancellationToken ct);
    Task<ModelSuggestion?> SuggestAsync(AssetReference asset, CancellationToken ct);
}
