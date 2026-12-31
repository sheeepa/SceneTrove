using SceneTrove.ApplicationContracts;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Modules.Selection.Contracts;
using static SceneTrove.UseCases.OrganizationMapping;

namespace SceneTrove.UseCases;

internal sealed class OrganizationCollections(OrganizationAccess access, ICollectionRules rules, IConditionPolicy policy)
{
    public async Task<long> SaveAsync(SmartCollection definition, long expected, string operation, CancellationToken ct)
    {
        var entry = Encode(definition, policy);
        var ctx = await access.StartAsync(ct);
        ctx.Select(entry.PackIds);
        var current = await access.CollectionsAsync(ctx, ct);
        string digest = Digest("save", expected, entry);
        if (OrganizationAccess.Replayed(operation, digest, current.Version, expected, current.LastOperation,
                                       current.LastDigest))
        {
            await access.FinishAsync(ctx, ct);
            return current.Version;
        }
        var next = rules.Save(current, ctx.Stamp.LibraryId, entry, operation, digest);
        return await access.SaveAsync(ctx, next, ct);
    }

    public async Task<long> DeleteAsync(string id, long expected, string operation, CancellationToken ct)
    {
        var ctx = await access.StartAsync(ct);
        var current = await access.CollectionsAsync(ctx, ct);
        string digest = Digest("delete", expected, id);
        if (OrganizationAccess.Replayed(operation, digest, current.Version, expected, current.LastOperation,
                                       current.LastDigest))
        {
            await access.FinishAsync(ctx, ct);
            return current.Version;
        }
        var next = rules.Remove(current, ctx.Stamp.LibraryId, id, operation, digest);
        return await access.SaveAsync(ctx, next, ct);
    }
}
