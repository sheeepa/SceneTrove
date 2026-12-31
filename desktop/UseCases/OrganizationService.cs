using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Modules.Selection.Contracts;
using static SceneTrove.UseCases.OrganizationMapping;

namespace SceneTrove.UseCases;

public sealed class OrganizationService : IOrganization
{
    readonly OrganizationAccess access;
    readonly OrganizationEdits edits;
    internal OrganizationEdits Edits => edits;
    readonly OrganizationCollections collections;
    readonly OrganizationEvaluation evaluation;
    readonly IConditionPolicy policy;

    public OrganizationService(ReadSnapshot snapshot, ICatalogReader catalog, ISearchReader search,
        IMetadataStore metadataStore, ICollectionStore collectionStore, IMetadataRules rules,
        ICollectionRules definitions, IConditionPolicy policy, TimeProvider clock, IOrganizationExtras? extras = null,ICommonMetadata? common=null)
    {
        this.policy = policy;
        access = new(snapshot, catalog, metadataStore, collectionStore, rules, definitions);
        edits = new(access, rules, clock,common);
        collections = new(access, definitions, policy);
        evaluation = new(access, catalog, search, policy, extras,common);
    }

    public async Task<OrganizationView> ReadAsync(AssetReference[] assets, CancellationToken ct)
    {
        var targets = Copy(assets, allowEmpty: true);
        var ctx = await access.StartAsync(ct);
        await access.CheckAsync(ctx, targets, ct);
        var book = await access.MetadataAsync(ctx, ct);
        var saved = await access.CollectionsAsync(ctx, ct);
        var rows = book.Rows.ToDictionary(r => r.Asset);
        var notes = targets.Select(a => Notes(rows.GetValueOrDefault(a) ?? MetadataEntry.Blank(a))).ToArray();
        // A definition with a missing member becomes unavailable, never a query over the remaining packs.
        var available = saved.Rows.Where(e => e.PackIds == null || e.PackIds.All(ctx.Packs.ContainsKey))
            .Select(e => Decode(e, policy)).ToArray();
        await access.FinishAsync(ctx, ct);
        return new(book.Version, saved.Version, notes, available, book.Undo.Length > 0);
    }

    public Task<EditPreview> PreviewAsync(AssetReference[] assets, MetadataPatch patch, long expectedVersion,
        CancellationToken ct) => edits.PreviewAsync(assets, patch, expectedVersion, ct);

    public Task<long> ApplyAsync(string operation, CancellationToken ct) => edits.ApplyAsync(operation, ct);

    public Task<long> UndoAsync(long expectedVersion, string operation, CancellationToken ct) =>
        edits.UndoAsync(expectedVersion, operation, ct);

    public Task<long> SuggestAsync(SuggestionInput[] suggestions, long expectedVersion, string operation,
        CancellationToken ct) => edits.SuggestAsync(suggestions, expectedVersion, operation, ct);

    public Task<long> AnalyzeAsync(IModelCenter models, AssetReference[] assets, long expectedVersion,
        string operation, CancellationToken ct) =>
        new OrganizationAnalysis(access, edits).RunAsync(models, assets, expectedVersion, operation, ct);

    public Task<EditPreview> PreviewMappedAsync(IReadOnlyDictionary<AssetReference,MetadataPatch> updates,
        long version,CancellationToken ct)=>edits.MappedAsync(updates,version,ct);

    public Task<EditPreview> PreviewDecisionAsync(SuggestionDecision[] decisions, long expectedVersion,
        CancellationToken ct) => edits.PreviewDecisionAsync(decisions, expectedVersion, ct);

    public Task<long> SaveCollectionAsync(SmartCollection collection, long expectedVersion, string operation,
        CancellationToken ct) => collections.SaveAsync(collection, expectedVersion, operation, ct);

    public Task<long> DeleteCollectionAsync(string id, long expectedVersion, string operation,
        CancellationToken ct) => collections.DeleteAsync(id, expectedVersion, operation, ct);

    public Task<CollectionEvaluation> EvaluateAsync(SmartCollection collection, CancellationToken ct) =>
        evaluation.EvaluateAsync(collection, ct);

    public Task<CollectionEvaluation> ReviewAsync(AssetReference[] assets, AssetCondition filter, CancellationToken ct) =>
        evaluation.ReviewAsync(assets, filter, ct);
}
