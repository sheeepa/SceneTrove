using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Modules.Search.Domain;

namespace SceneTrove.Modules.Search.Application;

public sealed partial class VectorSearch
{
    Dictionary<string,ReciprocalRankFusion.Votes> Fuse(string query, Candidate[] rows,
        IReadOnlyDictionary<string,CatalogItem> visible, CancellationToken ct)
    {
        // Only already authorized, current representations enter the lexical corpus.
        // Folder/path filters stay in the caller: path access is not implicit in a vector grant.
        IReadOnlyDictionary<string,double> text = new Dictionary<string,double>();
        if (!string.IsNullOrWhiteSpace(query))
        {
            if (store is not ITextRecall local) throw new ReadFailure("text_unavailable");
            if (rows.Length > 4096) throw new ReadFailure("over_budget");
            var fields = rows.Select(c =>
            {
                var entry = c.Entry;
                var item = visible[entry.AssetId];
                return new TextCandidate(entry.AssetId, string.Join("\n",
                    item.Name, VectorText.Words(item.Name), entry.Evidence?.ConfirmedName,
                    entry.Evidence?.Terms, item.FileFormat, item.MainColor));
            }).ToArray();
            text = local.Recall(query, fields, ct);
        }
        return ReciprocalRankFusion.Combine(rows.Select(c => new ReciprocalRankFusion.Input(
            c.Entry.AssetId, c.Signals.Document, c.Signals.Picture, c.Visual,
            text.TryGetValue(c.Entry.AssetId, out var match) ? match : null)).ToArray(), ct);
    }

    static FusionEvidence[] Explain(Candidate[] baseline, Candidate[] fused, RankedItem[] shown,
        Dictionary<string,ReciprocalRankFusion.Votes> votes)
    {
        static Dictionary<string,int?> Ranks(IEnumerable<string> ids) => ids.Select((id,i) => (id,i))
            .ToDictionary(x => x.id, x => (int?)(x.i + 1), StringComparer.Ordinal);
        var original = Ranks(baseline.Select(x => x.Entry.AssetId));
        var combined = Ranks(fused.Select(x => x.Entry.AssetId));
        var display = Ranks(shown.Select(x => x.Item.AssetId));
        return votes.Keys.Union(original.Keys).Union(combined.Keys).Order(StringComparer.Ordinal).Select(id =>
        {
            var v = votes.GetValueOrDefault(id);
            return new FusionEvidence(id, original.GetValueOrDefault(id), v.Document, v.Picture, v.Reference,
                v.Text, v.Total, combined.GetValueOrDefault(id), display.GetValueOrDefault(id));
        }).ToArray();
    }
}
