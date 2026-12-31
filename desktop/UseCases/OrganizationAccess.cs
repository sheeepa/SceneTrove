using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Selection.Contracts;

namespace SceneTrove.UseCases;

internal sealed record OrganizationContext(CatalogStamp Stamp, Dictionary<string, PackKey> Packs)
{
    internal PackKey[] Select(string[]? ids)
    {
        if (ids == null) return Packs.Values.ToArray();
        if (ids.Length is < 1 or > 128 || ids.Any(string.IsNullOrWhiteSpace) || ids.Distinct().Count() != ids.Length)
            throw new ReadFailure("invalid_input");
        return ids.Select(id => Packs.TryGetValue(id, out var key) ? key : throw new ReadFailure("not_available"))
            .ToArray();
    }
}

internal sealed class OrganizationAccess(ReadSnapshot reads, ICatalogReader catalog,
    IMetadataStore metadata, ICollectionStore collections, IMetadataRules rules, ICollectionRules definitions)
{
    internal async Task<OrganizationContext> StartAsync(CancellationToken ct)
    {
        if (reads.Restricted) throw new ReadFailure("not_available");
        var stamp = await reads.StartAsync(ct);
        var packs = await reads.PacksAsync(stamp, ct);
        return new(stamp, packs.ToDictionary(p => p.Key.PackId, p => p.Key, StringComparer.Ordinal));
    }

    internal Task FinishAsync(OrganizationContext ctx, CancellationToken ct) => reads.FinishAsync(ctx.Stamp, ct);

    internal async Task<CatalogItem> ResolveAsync(OrganizationContext ctx, AssetReference asset, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (asset.LibraryId != ctx.Stamp.LibraryId || string.IsNullOrWhiteSpace(asset.AssetId) ||
            string.IsNullOrWhiteSpace(asset.Revision)) throw new ReadFailure("not_available");
        var owner = await catalog.ContainingAsync(asset.AssetId, ct);
        if (!ctx.Packs.TryGetValue(owner, out var key)) throw new ReadFailure("not_available");
        var (item, _) = await reads.ResolveAsync(asset, ctx.Stamp, ct);
        if (item.SourceId != key.SourceId) throw new ReadFailure("not_available");
        return item;
    }

    internal async Task CheckAsync(OrganizationContext ctx, AssetReference[] references, CancellationToken ct)
    {
        if (references.Select(a => a.AssetId).Distinct().Count() != references.Length)
            throw new ReadFailure("invalid_input");
        foreach (var asset in references) await ResolveAsync(ctx, asset, ct);
    }

    internal async Task<MetadataBook> MetadataAsync(OrganizationContext ctx, CancellationToken ct)
    {
        var book = await metadata.ReadMetadataAsync(ctx.Stamp, ct);
        OrganizationBudget.Bytes(book);
        rules.Validate(book, ctx.Stamp.LibraryId);
        return book;
    }

    internal async Task<CollectionBook> CollectionsAsync(OrganizationContext ctx, CancellationToken ct)
    {
        var book = await collections.ReadCollectionsAsync(ctx.Stamp, ct);
        OrganizationBudget.Bytes(book);
        definitions.Validate(book, ctx.Stamp.LibraryId);
        return book;
    }

    internal async Task CheckVersionAsync(OrganizationContext ctx, long expected, CancellationToken ct)
    {
        if ((await MetadataAsync(ctx, ct)).Version != expected) throw new ReadFailure("stale_snapshot");
        await FinishAsync(ctx, ct);
    }

    internal async Task<long> SaveAsync(OrganizationContext ctx, MetadataBook next, CancellationToken ct,ApprovedEdit? approval=null)
    {
        OrganizationBudget.Bytes(next);
        await FinishAsync(ctx, ct);
        if (approval==null) await metadata.SaveMetadataAsync(ctx.Stamp, next.Version - 1, next, ct);
        else if (metadata is IEditReceipts writes) writes.SaveApproved(ctx.Stamp,next,approval,ct);
        else throw new ReadFailure("not_available");
        return next.Version;
    }

    internal async Task<long> SaveAsync(OrganizationContext ctx, CollectionBook next, CancellationToken ct)
    {
        OrganizationBudget.Bytes(next);
        await FinishAsync(ctx, ct);
        await collections.SaveCollectionsAsync(ctx.Stamp, next.Version - 1, next, ct);
        return next.Version;
    }

    internal static bool Replayed(string operation, string digest, long actualVersion, long expectedVersion,
        string lastOperation, string lastDigest)
    {
        if (operation is not { Length: >= 1 and <= 128 } || operation.StartsWith("edit-", StringComparison.Ordinal) ||
            !operation.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') || expectedVersion < 0)
            throw new ReadFailure("invalid_input");
        if (operation == lastOperation)
        {
            if (digest != lastDigest || expectedVersion != actualVersion - 1)
                throw new ReadFailure("operation_mismatch");
            return true;
        }
        if (actualVersion != expectedVersion) throw new ReadFailure("stale_snapshot");
        return false;
    }
}
