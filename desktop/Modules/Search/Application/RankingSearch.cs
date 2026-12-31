using System.Text;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Models.Contracts;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Modules.Search.Domain;
using static SceneTrove.Modules.Search.Domain.RankingFormula;
namespace SceneTrove.Modules.Search.Application;

public sealed partial class VectorSearch
{
    sealed record Candidate(VectorEntry Entry, Signals Signals, float? Visual, IVectorReader Reader, string Group, string? View, float Value = 0, float? Subject = null, int Rank = 0);

    async Task<(float[] Primary, float[]? Negative, float[]? Image)> EncodeQueryAsync(
        VectorGeneration active, ModelSpace profile, Dictionary<string,CatalogItem> eligible,
        VectorRequest query, CancellationToken ct)
    {
        float[]? image = query.Prepared?.Image;
        if (query.Prepared == null && query.SimilarId is { } id)
        {
            if (!eligible.TryGetValue(id, out var original)) throw new ReadFailure("not_available");
            image = store.Rows(active.Id, new Dictionary<string,CatalogItem> { [id] = original }, ct)
                .SingleOrDefault()?.Picture ?? throw new ReadFailure("no_preview");
        }
        if (query.Reference is { } png)
        {
            ValidateImage(png);
            image ??= (await models.EncodeAsync(profile, EncodingRole.Pictures, [], [png], false, ct))[0];
        }
        float[]? primary = image;
        if (query.Prepared?.Mode == "combined") primary = query.Prepared.Combined;
        else if (image == null || query.Prepared?.Mode == "split")
            primary = (await models.EncodeAsync(profile, EncodingRole.Query, [query.Query], [], false, ct))[0];
        else if (!string.IsNullOrWhiteSpace(query.Query))
            primary = (await models.EncodeAsync(profile, EncodingRole.Combined, [query.Query],
                [query.Reference ?? throw new ReadFailure("no_preview")], false, ct))[0];
        var negative = query.Without == null ? null :
            (await models.EncodeAsync(profile, EncodingRole.Query, [query.Without], [], false, ct))[0];
        return (primary ?? throw new ReadFailure("invalid_embedding"), negative, image);
    }

    static Signals Compare(VectorData row, float[] input, float[]? negative, bool documents)
    {
        float? doc = documents ? Dot(row.Document, input) : null;
        float? pic = row.Picture == null ? null : Dot(row.Picture, input);
        float? margin = null;
        if (negative != null)
        {
            if (doc.HasValue) margin = doc - Dot(row.Document, negative);
            if (pic.HasValue) margin = Math.Min(margin ?? float.PositiveInfinity, pic.Value - Dot(row.Picture!, negative));
        }
        return new(doc, pic, margin);
    }

    public Task<RankingResult> QueryAsync(CatalogStamp stamp, CatalogItem[] items, VectorRequest request, CancellationToken ct) =>
        RankAsync([new(stamp, items, null)], request, false, ct);

    async Task<RankingResult> RankAsync(SearchPartition[] partitions, VectorRequest request, bool across, CancellationToken ct)
    {
        if (request.Limit is < 1 or > 200 || string.IsNullOrWhiteSpace(request.Query) &&
            request.Reference == null && request.SimilarId == null && request.Prepared == null || request.Query.Any(char.IsControl) ||
            Encoding.UTF8.GetByteCount(request.Query) > 512 ||
            request.Without is { } without && (string.IsNullOrWhiteSpace(without) ||
            without.Any(char.IsControl) || Encoding.UTF8.GetByteCount(without) > 512))
            throw new ReadFailure("invalid_input");
        var groups = OpenGroups(partitions, across, ct);
        var active = groups[0].Generation;
        var epoch = GenerationKey(groups, across);
        var eligible = groups.SelectMany(g => g.Visible.Values.Select(item => item with { AssetId = g.Prefix + item.AssetId }))
            .ToDictionary(x => x.AssetId, StringComparer.Ordinal);
        if (eligible.Count == 0) return new(epoch, [], 0, 0, 0, false, false);
        bool captions = active.CaptionSpace != null;
        if (request.Prepared is { } prepared && (prepared.Space != active.Space || prepared.Epoch != epoch))
            throw new ReadFailure("stale_snapshot");
        var profile = Reader(active);
        await models.PrepareAsync(profile, captions, false, ct);
        var (primary, negative, image) = await EncodeQueryAsync(active, profile, eligible, request, ct);
        bool documents = image == null || !string.IsNullOrWhiteSpace(request.Query) || request.Prepared?.Mode == "dual";
        bool split = request.Prepared?.Mode == "split";
        var rows = new List<Candidate>(eligible.Count);
        int covered = 0, excluded = 0, insufficient = 0;
        foreach (var group in groups)
        foreach (var row in group.Reader.Rows(group.Generation.Id, group.Visible, ct))
        {
            // One asset gets one vote. Choose the view before computing lane statistics.
            var best = row;
            string? view = row.Entry.Evidence?.Primary;
            foreach (var angle in row.Entry.Evidence?.Angles ?? [])
            {
                ct.ThrowIfCancellationRequested();
                var vector = group.Reader.LoadVector(angle.Key) ?? throw new ReadFailure("invalid_index");
                float Relevance(float[] v) => split ? (Dot(v, primary) + Dot(v, image!)) / 2 : Dot(v, primary);
                if (best.Picture != null && Relevance(vector) <= Relevance(best.Picture)) continue;
                best = row with { Picture = vector, Entry = row.Entry with { ImageKey = angle.Key } };
                view = FormattableString.Invariant($"orbit_{angle.Orbit}");
            }
            // A requested image comparison cannot be established by a text-only entry.
            // The explicit dual route is the only route that also requests text neighbours.
            if (image!=null && best.Picture==null && request.Prepared?.Mode!="dual") continue;
            covered++;
            if (row.Entry.AssetId == request.SimilarId)
            {
                excluded++;
                continue;
            }
            var signals = Compare(best, primary, negative, documents);
            float? visual = split && best.Picture != null ? Dot(best.Picture, image!) : null;
            if (visual.HasValue && negative != null)
                signals = signals with { Margin = Math.Min(signals.Margin ?? float.PositiveInfinity,
                    visual.Value - Dot(best.Picture!, negative)) };
            // Only an explicitly confirmed title can establish a literal, exact match.
            // Semantic similarity does not establish identity or prove an absence.
            string groupName = negative != null ? "review" :
                image != null ? "alternative" :
                string.Equals(row.Entry.Evidence?.ConfirmedName?.Trim(), request.Query.Trim(), StringComparison.OrdinalIgnoreCase)
                    ? "exact" : signals.Picture.HasValue && signals.Document.HasValue ? "alternative" : "related";
            rows.Add(new(best.Entry with { AssetId = group.Prefix + row.Entry.AssetId }, signals, visual,
                group.Reader, groupName, view));
        }
        var docs = Lane.Of(rows.Select(c => c.Signals.Document));
        var images = Lane.Of(rows.Select(c => c.Signals.Picture));
        bool corroborated = image == null && eligible.Count >= 32 && rows.Any(r => r.Entry.CaptionKey != null);
        var visualLane = Lane.Of(rows.Select(c => c.Visual));
        var scored = rows.Select(c => c with
        {
            Value = split && images.Count != 0
                ? (docs.Z(c.Signals.Document) + images.Z(c.Signals.Picture) + visualLane.Z(c.Visual)) / 3f
                : Score(c.Signals, docs, images, corroborated)
        }).ToArray();
        var ordered = scored.OrderByDescending(c => c.Group == "exact").ThenByDescending(c => c.Value)
            .ThenBy(c => c.Entry.AssetId, StringComparer.Ordinal).Take(ReciprocalRankFusion.Window).ToArray();
        // The eligibility and rejection policy still uses the original calibrated inputs.
        // Fused scores only select and order candidates. They never increase confidence.
        var peak = ordered.Length == 0 ? 0 : ordered.Max(c => c.Value);
        Dictionary<string,ReciprocalRankFusion.Votes>? votes = request.FuseRanks
            ? Fuse(request.Query, scored, eligible, ct) : null;
        var window = votes == null ? ordered : scored.Where(c => c.Group == "exact" || votes.ContainsKey(c.Entry.AssetId))
            .OrderByDescending(c => c.Group == "exact")
            .ThenByDescending(c => votes.GetValueOrDefault(c.Entry.AssetId).Total)
            .ThenByDescending(c => c.Value).ThenBy(c => c.Entry.AssetId, StringComparer.Ordinal)
            .Take(ReciprocalRankFusion.Window).ToArray();
        var candidates = window.Select((c, i) => c with { Rank = i + 1 }).ToArray();
        bool present = !corroborated;
        var kept = new List<Candidate>();
        foreach (var candidate in candidates)
        {
            ct.ThrowIfCancellationRequested();
            var (verdict, strong) = Assess(candidate.Signals, candidate.Value, peak, rows.Count,
                docs, images, corroborated, image != null);
            if (candidate.Group == "exact") { present = true; kept.Add(candidate); }
            else if (verdict == Verdict.Forbidden) excluded++;
            else if (verdict == Verdict.Unknown) insufficient++;
            else { present |= strong; kept.Add(candidate); }
        }
        if (!present) { insufficient += kept.Count; kept.Clear(); }
        bool refined = await RerankAsync(profile, primary, request.Deep && documents, corroborated, kept, votes, ct);
        ct.ThrowIfCancellationRequested();
        foreach (var group in groups)
            if (group.Reader.Inspect().Epoch != group.Epoch || !Available(group.Generation, group.Stamp))
                throw new ReadFailure("stale_snapshot");
        var ranked = kept.OrderBy(c => c.Group switch { "exact" => 0, "alternative" => 1, "related" => 2, _ => 3 })
            .Take(request.Limit).Select(c => new RankedItem(eligible[c.Entry.AssetId],
            c.Value, c.Signals.Document, c.Signals.Picture, c.Subject, c.Signals.Margin, c.Entry.CaptionKey != null, c.Rank, c.Group, c.View)).ToArray();
        return new(epoch, ranked, rows.Count, excluded, insufficient,
            covered < eligible.Count || rows.Count > candidates.Length || kept.Count > request.Limit, refined,
            votes == null ? null : Explain(ordered, window, ranked, votes));
    }

    async Task<bool> RerankAsync(ModelSpace model, float[] query, bool deep, bool corroborated,
        List<Candidate> kept, Dictionary<string,ReciprocalRankFusion.Votes>? votes, CancellationToken ct)
    {
        if ((!deep && !corroborated) || kept.Count == 0) return false;
        var head = kept.Take(20).ToArray();
        float[] scores = head.Select(c => c.Value).ToArray();
        if (votes != null)
        {
            var totals = head.Select(c => (float?)votes.GetValueOrDefault(c.Entry.AssetId).Total).ToArray();
            var lane = Lane.Of(totals);
            scores = totals.Select(lane.Z).ToArray();
        }
        bool refined = false;
        if (deep)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                var subjects = new List<float>(head.Length);
                foreach (var batch in head.Chunk(8))
                {
                    var vectors = await models.EncodeAsync(model, EncodingRole.Documents,
                        batch.Select(h => h.Entry.Subject).ToArray(), [], false, deadline.Token);
                    foreach (var vector in vectors) subjects.Add(Dot(vector, query));
                }
                deadline.Token.ThrowIfCancellationRequested();
                scores = Refine(scores, head.Select(c => c.Signals).ToArray(), subjects.ToArray(), corroborated);
                for (int i = 0; i < head.Length; i++) head[i] = head[i] with { Subject = subjects[i] };
                refined = true;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (ReadFailure e) when (e.Code is "model_unavailable" or "invalid_embedding") { }
        }
        ct.ThrowIfCancellationRequested();
        int[] order;
        if (corroborated)
        {
            var docs = head.Select(c => c.Reader.LoadVector(c.Entry.DocumentKey) ?? throw new ReadFailure("invalid_index")).ToArray();
            var pictures = head.Select(c => c.Entry.ImageKey == null ? null : c.Reader.LoadVector(c.Entry.ImageKey)).ToArray();
            order = Spread(scores, (x,y) => pictures[x] is { } a && pictures[y] is { } b
                ? (Dot(docs[x], docs[y]) + Dot(a, b)) * 0.5f : Dot(docs[x], docs[y]));
        }
        else order = Enumerable.Range(0, scores.Length).OrderByDescending(i => scores[i]).ToArray();
        for (int i = 0; i < order.Length; i++) kept[i] = head[order[i]];
        return refined;
    }
}
