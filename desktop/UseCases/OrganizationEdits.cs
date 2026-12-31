using System.Text.Json;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.UseCases.OrganizationMapping;

namespace SceneTrove.UseCases;

internal sealed class OrganizationEdits(OrganizationAccess access, IMetadataRules rules, TimeProvider clock,ICommonMetadata? common=null)
{
    sealed record Plan(CatalogStamp Stamp, long Version, byte[] Payload, string Digest, DateTimeOffset Expires);
    readonly Dictionary<string, Plan> plans = new(StringComparer.Ordinal);
    readonly Lock gate = new();

    public Task<EditPreview> PreviewAsync(AssetReference[] assets, MetadataPatch patch, long expected,
        CancellationToken ct)
    {
        var input = Patch(patch);
        return PlanAsync(Copy(assets, OrganizationBudget.MaxBatch), expected, row => rules.Edit(row, input), ct);
    }

    internal Task<EditPreview> MappedAsync(IReadOnlyDictionary<AssetReference,MetadataPatch> updates,
        long version,CancellationToken ct)
    {
        var targets=Copy(updates.Keys.ToArray(),OrganizationBudget.MaxBatch);
        var changes=updates.ToDictionary(p=>p.Key,p=>Patch(p.Value));
        return PlanAsync(targets,version,entry=>rules.Edit(entry,changes[entry.Asset]),ct);
    }

    public Task<EditPreview> PreviewDecisionAsync(SuggestionDecision[] decisions, long expected, CancellationToken ct)
    {
        var groups = Copy(decisions, OrganizationBudget.MaxBatch).ToLookup(d => d.Asset);
        return PlanAsync(groups.Select(g => g.Key).ToArray(), expected, row =>
            groups[row.Asset].Aggregate(row, (entry, d) => rules.Decide(entry, d.Id, d.Accept)), ct);
    }

    async Task<EditPreview> PlanAsync(AssetReference[] targets, long expected, Func<MetadataEntry, MetadataEntry> edit,
        CancellationToken ct)
    {
        var ctx = await access.StartAsync(ct);
        await access.CheckAsync(ctx, targets, ct);
        var current = await access.MetadataAsync(ctx, ct);
        if (current.Version != expected) throw new ReadFailure("stale_snapshot");
        var rows = current.Rows.ToDictionary(r => r.Asset);
        var changes = new List<MetadataEntry>();
        var differences = new List<MetadataDifference>();
        int payloadBytes = 0;
        foreach (var asset in targets)
        {
            ct.ThrowIfCancellationRequested();
            var before = rows.GetValueOrDefault(asset) ?? MetadataEntry.Blank(asset);
            var after = edit(before);
            if (Digest("row", 0, before) == Digest("row", 0, after)) continue;
            OrganizationBudget.AddRow(ref payloadBytes, after);
            changes.Add(after);
            differences.Add(new(Notes(before), Notes(after)));
        }
        if (changes.Count == 0) throw new ReadFailure("no_changes");
        string operation = "edit-" + Guid.NewGuid().ToString("N");
        var changed = changes.ToArray();
        var digest = Digest("edit", expected, changed);
        // Check the entire proposed book (including sibling aliases) before displaying a plan.
        var candidate = rules.Next(current, ctx.Stamp.LibraryId, changed, operation, digest, false);
        common?.CheckTerms(ctx.Stamp,candidate,ct);
        OrganizationBudget.Bytes(candidate);
        var payload = JsonSerializer.SerializeToUtf8Bytes(changed);
        await access.CheckVersionAsync(ctx, expected, ct);
        var now = clock.GetUtcNow();
        lock (gate)
        {
            foreach (var id in plans.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToArray())
                plans.Remove(id);
            while (plans.Count >= 16 || plans.Values.Sum(p => p.Payload.Length) + payload.Length > OrganizationBudget.MaxPlans)
                plans.Remove(plans.MinBy(p => p.Value.Expires).Key);
            plans.Add(operation, new(ctx.Stamp, expected, payload, digest, now.AddMinutes(5)));
        }
        return new(operation, expected, differences.ToArray());
    }

    public async Task<long> ApplyAsync(string operation, CancellationToken ct,ApprovedEdit? approval=null)
    {
        if (operation is not { Length: 37 } || !operation.StartsWith("edit-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(operation.AsSpan(5), "N", out _)) throw new ReadFailure("invalid_input");
        var ctx = await access.StartAsync(ct);
        var current = await access.MetadataAsync(ctx, ct);
        Plan? plan;
        lock (gate) plans.TryGetValue(operation, out plan);
        if (current.LastOperation == operation)
        {
            if (approval!=null) throw new ReadFailure("stale_snapshot");
            if (plan != null && current.LastDigest != plan.Digest) throw new ReadFailure("operation_mismatch");
            await access.FinishAsync(ctx, ct);
            return current.Version;
        }
        if (plan == null || plan.Stamp != ctx.Stamp || plan.Expires <= clock.GetUtcNow() ||
            plan.Version != current.Version) throw new ReadFailure("stale_snapshot");
        var changes = JsonSerializer.Deserialize<MetadataEntry[]>(plan.Payload)
            ?? throw new ReadFailure("invalid_metadata");
        if (Digest("edit", plan.Version, changes) != plan.Digest) throw new ReadFailure("operation_mismatch");
        await access.CheckAsync(ctx, changes.Select(r => r.Asset).ToArray(), ct);
        var next = rules.Next(current, ctx.Stamp.LibraryId, changes, operation, plan.Digest, false);
        if (plan.Expires <= clock.GetUtcNow()) throw new ReadFailure("stale_snapshot");
        if (approval!=null && (changes.Length!=1 || changes[0].Asset!=approval.Receipt.Target))
            throw new ReadFailure("not_available");
        common?.CheckTerms(ctx.Stamp,next,ct);
        var version = await access.SaveAsync(ctx, next, ct,approval);
        lock (gate) plans.Remove(operation);
        return version;
    }

    public async Task<long> UndoAsync(long expected, string operation, CancellationToken ct,ApprovedEdit? approval=null)
    {
        var ctx = await access.StartAsync(ct);
        var current = await access.MetadataAsync(ctx, ct);
        string digest = Digest("undo", expected, ctx.Stamp.LibraryId);
        if (OrganizationAccess.Replayed(operation, digest, current.Version, expected, current.LastOperation,
                                       current.LastDigest))
        {
            await access.FinishAsync(ctx, ct);
            return current.Version;
        }
        if (approval!=null && (current.Undo.Length!=1 || current.Undo[0].Asset!=approval.Receipt.Target))
            throw new ReadFailure("not_available");
        await access.CheckAsync(ctx, current.Undo.Select(r => r.Asset).ToArray(), ct);
        var next = rules.Next(current, ctx.Stamp.LibraryId, [], operation, digest, true);
        common?.CheckTerms(ctx.Stamp,next,ct);
        return await access.SaveAsync(ctx, next, ct,approval);
    }

    public async Task<long> SuggestAsync(SuggestionInput[] suggestions, long expected, string operation,
        CancellationToken ct)
    {
        var inputs = Copy(suggestions, OrganizationBudget.MaxBatch).Select(s => (s.Asset, Value: Pending(s))).ToArray();
        OrganizationBudget.Bytes(inputs.Select(i => new { i.Asset, i.Value }).ToArray());
        var ctx = await access.StartAsync(ct);
        var groups = inputs.ToLookup(s => s.Asset);
        await access.CheckAsync(ctx, groups.Select(g => g.Key).ToArray(), ct);
        var current = await access.MetadataAsync(ctx, ct);
        string digest = Digest("suggest", expected, inputs.Select(i => new { i.Asset, i.Value }).ToArray());
        if (OrganizationAccess.Replayed(operation, digest, current.Version, expected, current.LastOperation,
                                       current.LastDigest))
        {
            await access.FinishAsync(ctx, ct);
            return current.Version;
        }
        return await SaveSuggestionsAsync(ctx, current, groups, operation, digest, ct);
    }

    internal async Task<long> SaveSuggestionsAsync(OrganizationContext ctx, MetadataBook current,
        ILookup<AssetReference, (AssetReference Asset, Proposal Value)> groups, string operation, string digest,
        CancellationToken ct)
    {
        var rows = current.Rows.ToDictionary(r => r.Asset);
        var changes = new List<MetadataEntry>();
        foreach (var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var previous = rows.GetValueOrDefault(group.Key) ?? MetadataEntry.Blank(group.Key);
            var after = group.Aggregate(previous, (entry, item) => rules.Suggest(entry, item.Value));
            if (after != previous) changes.Add(after);
        }
        if (changes.Count == 0)
        {
            await access.CheckVersionAsync(ctx, current.Version, ct);
            return current.Version;
        }
        var next = rules.Next(current, ctx.Stamp.LibraryId, changes.ToArray(), operation, digest, false);
        common?.CheckTerms(ctx.Stamp,next,ct);
        return await access.SaveAsync(ctx, next, ct);
    }
}
