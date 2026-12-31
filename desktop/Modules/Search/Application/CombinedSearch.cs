using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.Modules.Search.Application;

public sealed partial class VectorSearch
{
    // A query is encoded once. Normalisation, refusals and deep ordering run over the
    // approved union. Per-library z scores are never compared or interleaved.
    sealed record Group(string Prefix, CatalogStamp Stamp, IVectorReader Reader, string Epoch,
        VectorGeneration Generation, Dictionary<string,CatalogItem> Visible);

    public Task<RankingResult> AcrossAsync(SearchPartition[] partitions, VectorRequest request, CancellationToken ct)
    {
        if (partitions.Length is < 1 or > 9 || request.SimilarId != null || request.Prepared != null ||
            partitions.Select(p => p.Stamp.LibraryId).Distinct().Count() != partitions.Length)
            throw new ReadFailure("invalid_input");
        return RankAsync(partitions, request, true, ct);
    }

    public string AcrossGeneration(SearchPartition[] partitions,CancellationToken ct)
    {
        if(partitions.Length is <1 or >9 || partitions.Select(p=>p.Stamp.LibraryId).Distinct().Count()!=partitions.Length)
            throw new ReadFailure("invalid_input");
        return GenerationKey(OpenGroups(partitions,true,ct),true);
    }

    static string GenerationKey(Group[] groups, bool across) => across
        ? Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            groups.Select(g => new { g.Prefix, g.Epoch, g.Generation })))) : groups[0].Epoch;

    Group[] OpenGroups(SearchPartition[] partitions, bool across, CancellationToken ct)
    {
        List<Group> groups = [];
        foreach (var p in partitions)
        {
            ct.ThrowIfCancellationRequested();
            var reader = p.External ?? store;
            var state = reader.Inspect();
            if (state.Active is not { } active)
                throw new ReadFailure(across ? "index_missing" : "model_unavailable");
            if (across && (active.Scope != VectorScope.From(p.Stamp) || active.Documents != active.Eligible))
                throw new ReadFailure("stale_snapshot");
            if (groups.Count > 0 && groups[0].Generation.Space != active.Space)
                throw new ReadFailure("incompatible_model");
            if (!Available(active, p.Stamp)) throw new ReadFailure("model_unavailable");
            groups.Add(new(across ? p.Stamp.LibraryId + "/" : "", p.Stamp, reader, state.Epoch, active,
                p.Items.ToDictionary(i => i.AssetId, StringComparer.Ordinal)));
        }
        return groups.ToArray();
    }
}
