using SceneTrove.Kernel;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.UseCases;

public sealed partial class ModelCenter
{
    // Cursors refer to a bounded in-process result. Revalidate the libraries and
    // model generation, without re-encoding the query or requesting another review.
    public Task<bool> ValidateAcrossAsync(CatalogStamp expected,SearchPartition[] partitions,
        string generation,CancellationToken ct)=>Run(async token=>
    {
        if(await SessionAsync(token)!=expected || partitions.Any(p=>
                p.External==null?p.Stamp!=expected:p.Stamp.LibraryId==expected.LibraryId))
            throw new ReadFailure("stale_snapshot");
        var current=vectors.AcrossGeneration(partitions,token)+"."+models.Inventory().Revision;
        await Recheck(expected,token);
        if(generation!=current)throw new ReadFailure("stale_snapshot");
        return true;
    },ct);

    // Only the active desktop session can provide the encoder. Other libraries supply data, never code.
    public Task<RankingResult> AcrossAsync(CatalogStamp expected, SearchPartition[] partitions,
        VectorRequest request, CancellationToken ct) => Run(async token =>
    {
        if (await SessionAsync(token) != expected || partitions.Any(p =>
            p.External == null ? p.Stamp != expected : p.Stamp.LibraryId == expected.LibraryId))
            throw new ReadFailure("stale_snapshot");
        var revision = models.Inventory().Revision;
        var result = await vectors.AcrossAsync(partitions, request, token);
        await Recheck(expected, token);
        if (models.Inventory().Revision != revision) throw new ReadFailure("stale_snapshot");
        return result with { Generation = result.Generation + "." + revision };
    }, ct);
}
