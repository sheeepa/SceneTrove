using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.UseCases.OrganizationMapping;

namespace SceneTrove.UseCases;

internal sealed class OrganizationAnalysis(OrganizationAccess access, OrganizationEdits edits)
{
    static string? Clean(string? text, int limit)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var normalized = string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= limit ? normalized : null;
    }

    static Proposal? Candidate(ModelSuggestion suggestion)
    {
        string? category = Clean(suggestion.Category, 128);
        string?[] values = [category, Clean(suggestion.Part, 320), Clean(suggestion.Colors, 320),
            Clean(suggestion.Materials, 320), Clean(suggestion.Wear, 320), Clean(suggestion.Structure, 320),
            Clean(suggestion.Style, 320)];
        var present = values.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (present.Length == 0) return null;
        // A model may suggest tag names, but cannot create a hierarchy, set physical
        // measurements, decide a license or change a catalog item's identity or form.
        var tags = present.Where(v => v.Length <= 64 && v is not ("." or "..") && v.IndexOfAny(['/', '\\']) < 0);
        var title = category == null ? null :
            Clean(string.Join(" ", new[] { values[2], values[3], category }.OfType<string>()), 160) ?? category;
        return new(Digest("candidate", 0, suggestion), suggestion.Model, title, category,
            string.Join(" · ", present), tags.ToArray(), "Pending");
    }

    public async Task<long> RunAsync(IModelCenter models, AssetReference[] assets,
        long expected, string operation, CancellationToken ct)
    {
        if (models == null) throw new ReadFailure("model_unavailable");
        var targets = Copy(assets, OrganizationBudget.MaxBatch);
        var ctx = await access.StartAsync(ct);
        await access.CheckAsync(ctx, targets, ct);
        var book = await access.MetadataAsync(ctx, ct);
        var digest = Digest("analyze", expected, targets);
        if (OrganizationAccess.Replayed(operation, digest, book.Version, expected, book.LastOperation, book.LastDigest))
        {
            await access.FinishAsync(ctx, ct);
            return book.Version;
        }

        var results = new List<(AssetReference Asset, Proposal Value)>();
        foreach (var asset in targets)
        {
            await access.FinishAsync(ctx, ct);
            var response = await models.SuggestAsync(asset, ct);
            if (response == null) continue;
            if (response.Asset != asset) throw new ReadFailure("stale_snapshot");
            if (Candidate(response) is { } candidate) results.Add((asset, candidate));
        }
        await access.CheckVersionAsync(ctx, expected, ct);
        await access.CheckAsync(ctx, targets, ct);
        return await edits.SaveSuggestionsAsync(ctx, book, results.ToLookup(r => r.Asset), operation, digest, ct);
    }
}
