using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.UseCases;

public sealed partial class RelationService
{
    private sealed record PendingRepair(AssetReference Root, Relocation[] Choices, RepairLayout Layout,
        CatalogStamp Stamp, long Version, DateTimeOffset Expires);
    private readonly Dictionary<string, PendingRepair> staged = [];
    private readonly Lock plans = new();
    private static RepairOutput[] Outputs(RepairFile[] files) =>
        files.Select(f => new RepairOutput(f.Source, f.Key, f.Bytes, f.Sha256)).ToArray();

    private async Task CheckAreaAsync(CatalogStamp stamp, CancellationToken ct)
    {
        if (!await source.RepairAreaAvailableAsync(stamp, workspace.ManagedRoot, ct).ConfigureAwait(false))
            throw new ReadFailure("workspace_in_use");
        await CheckAsync(stamp, ct).ConfigureAwait(false);
    }

    public async Task<RepairPreview> PreviewRepairAsync(AssetReference root, RepairChoice[] choices, CancellationToken ct)
    {
        if (choices.Length > 128) throw new ReadFailure("over_budget");
        var requests = choices.Select(c => new Relocation(c.Owner, c.Role, c.TargetKey, c.Candidate)).ToArray();
        var view = await ReadAsync(ct).ConfigureAwait(false);
        var plan = engine.Plan(view, root, requests, ct);
        if (plan.Problems.Length == 0)
        {
            try
            {
                await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
                var inputs = await InputsAsync(view.Stamp, plan.Files, ct).ConfigureAwait(false);
                await VerifyAsync(plan, inputs, ct).ConfigureAwait(false);
            }
            catch (ReadFailure problem) when (problem.Code is "unresolved_reference" or "reference_mismatch"
                or "workspace_in_use" or "over_budget" or "source_changed")
            { plan = plan with { Problems = [problem.Code] }; }
        }
        await CheckAsync(view.Stamp, ct).ConfigureAwait(false);
        var expires = clock.GetUtcNow().AddMinutes(10);
        string? operation = null;
        if (plan.Problems.Length == 0)
        {
            operation = Guid.NewGuid().ToString("N");
            lock (plans)
            {
                if (staged.Count >= 16) staged.Remove(staged.MinBy(p => p.Value.Expires).Key);
                staged.Add(operation, new(root, requests, plan, view.Stamp, view.Version, expires));
            }
        }
        return new(operation, root, Outputs(plan.Files), plan.Files.Sum(f => f.Bytes), expires, plan.Problems);
    }

    // A receipt is evidence, not a grant. Reacquire the exact current revisions and rights even when
    // a different source has changed the library epoch since publication.
    private static Dictionary<AssetReference, RelationFact> Permitted(RelationSnapshot view) => view.Items
        .Where(f => f.Asset.LibraryId == view.Stamp.LibraryId && f.Current && f.Online && f.CanCopy)
        .ToDictionary(f => f.Asset);

    private static bool Visible(Dictionary<AssetReference, RelationFact> permitted, RepairBatch batch) =>
        batch.Files.All(f => permitted.TryGetValue(f.Source, out var fact) && fact.Bytes == f.Bytes &&
            string.Equals(fact.Sha256, f.Sha256, StringComparison.OrdinalIgnoreCase));

    private async Task<RelationSnapshot> CommitBatchAsync(RelationSnapshot view, RepairBatch batch, CancellationToken ct)
    {
        var document = engine.Transition(view, batch);
        await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
        var version = await source.CommitAsync(view.Stamp, view.Version, Guid.NewGuid().ToString("N"),
            document, ct).ConfigureAwait(false);
        if (version != view.Version + 1) throw new ReadFailure("stale_snapshot");
        return view with { Decisions = document, Version = version };
    }

    public async Task<RepairReceipt> PublishRepairAsync(string operation, CancellationToken ct)
    {
        await writer.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var view = await ReadAsync(ct).ConfigureAwait(false);
            if (engine.Batches(view).SingleOrDefault(b => b.Operation == operation) is { } prior)
                return await ReconcileAsync(view, prior, ct).ConfigureAwait(false);

            PendingRepair? pending;
            lock (plans) staged.Remove(operation, out pending);
            if (pending == null || pending.Stamp != view.Stamp || view.Version != pending.Version ||
                pending.Expires <= clock.GetUtcNow()) throw new ReadFailure("stale_snapshot");
            var plan = engine.Plan(view, pending.Root, pending.Choices, ct);
            if (plan.Problems.Length > 0 || !plan.Files.SequenceEqual(pending.Layout.Files) ||
                !plan.References.SequenceEqual(pending.Layout.References)) throw new ReadFailure("stale_snapshot");

            await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
            var inputs = await InputsAsync(view.Stamp, plan.Files, ct).ConfigureAwait(false);
            if (pending.Expires <= clock.GetUtcNow()) throw new ReadFailure("stale_snapshot");
            var batch = new RepairBatch(operation, pending.Root, plan.Files, "staging", null, view.Stamp.ScopeEpoch);
            view = await CommitBatchAsync(view, batch, ct).ConfigureAwait(false);
            await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
            async Task Authorize(CancellationToken check)
            {
                await CheckAreaAsync(pending.Stamp, check).ConfigureAwait(false);
                if (pending.Expires <= clock.GetUtcNow()) throw new ReadFailure("stale_snapshot");
            }
            var proof = await workspace.StageAsync(batch, inputs, (actual, stop) => VerifyAsync(plan, actual, stop), Authorize, ct)
                .ConfigureAwait(false);
            inputs.Clear();
            // Revalidate every source after staging, including manually selected replacement files.
            _ = await InputsAsync(view.Stamp, plan.Files, ct).ConfigureAwait(false);
            if (pending.Expires <= clock.GetUtcNow()) throw new ReadFailure("stale_snapshot");
            batch = batch with { Phase = "publishing", Proof = proof };
            view = await CommitBatchAsync(view, batch, ct).ConfigureAwait(false);
            await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
            await workspace.MoveAsync(batch, "staged", "published", Authorize, ct).ConfigureAwait(false);
            return await ReconcileAsync(view, batch, ct).ConfigureAwait(false);
        }
        finally { writer.Release(); }
    }

    private static RepairReceipt Receipt(RepairBatch batch, RepairLocation actual) =>
        new(batch.Operation, batch.Root, actual.State, actual.Verified ? actual.Directory : null,
            Outputs(batch.Files), actual.Verified);

    // An interrupted publish or move may already have reached its destination. Inspect before committing
    // the outcome. Do not repeat the file operation or reinterpret an unknown location as a new plan.
    private async Task<RepairReceipt> ReconcileAsync(RelationSnapshot view, RepairBatch batch, CancellationToken ct)
    {
        if (!Visible(Permitted(view), batch)) throw new ReadFailure("not_available");
        await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
        var actual = await workspace.LocateAsync(batch, ct).ConfigureAwait(false);
        if (!actual.Verified || actual.State == "staged")
        {
            await CheckAsync(view.Stamp, ct).ConfigureAwait(false);
            return Receipt(batch, new(actual.State == "conflict" ? "conflict" : "interrupted", null, false));
        }
        if (actual.State != batch.Phase)
        {
            if (batch.Phase is not ("publishing" or "holding" or "restoring"))
                throw new ReadFailure("repair_conflict");
            await CommitBatchAsync(view, batch with { Phase = actual.State }, ct).ConfigureAwait(false);
        }
        await CheckAsync(view.Stamp, ct).ConfigureAwait(false);
        return Receipt(batch, actual);
    }

    public async Task<RepairReceipt[]> RepairHistoryAsync(CancellationToken ct)
    {
        var view = await ReadAsync(ct).ConfigureAwait(false);
        var rows = new List<RepairReceipt>();
        long budget = 128 << 20;
        var permitted = Permitted(view);
        await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
        foreach (var batch in engine.Batches(view).Reverse())
        {
            ct.ThrowIfCancellationRequested();
            if (!Visible(permitted, batch)) continue;
            var bytes = batch.Files.Sum(f => f.Bytes);
            if (bytes > budget)
            {
                rows.Add(Receipt(batch, new("unchecked", null, false)));
                continue;
            }
            budget -= bytes;
            var actual = await workspace.LocateAsync(batch, ct).ConfigureAwait(false);
            if (actual.State != batch.Phase)
                actual = new(actual.State == "conflict" ? "conflict" : "interrupted", null, false);
            rows.Add(Receipt(batch, actual));
        }
        await CheckAsync(view.Stamp, ct).ConfigureAwait(false);
        return rows.ToArray();
    }

    public async Task<RepairReceipt> MoveRepairAsync(string operation, bool restore, CancellationToken ct)
    {
        await writer.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var view = await ReadAsync(ct).ConfigureAwait(false);
            var batch = engine.Batches(view).SingleOrDefault(b => b.Operation == operation)
                ?? throw new ReadFailure("not_available");
            if (!Visible(Permitted(view), batch)) throw new ReadFailure("not_available");
            string from = restore ? "held" : "published";
            string to = restore ? "published" : "held";
            if (batch.Phase != from)
                return await ReconcileAsync(view, batch, ct).ConfigureAwait(false);

            await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
            if (await workspace.LocateAsync(batch, ct).ConfigureAwait(false) is not { Verified: true } location ||
                location.State != from) throw new ReadFailure("repair_conflict");
            batch = batch with { Phase = restore ? "restoring" : "holding" };
            view = await CommitBatchAsync(view, batch, ct).ConfigureAwait(false);
            await CheckAreaAsync(view.Stamp, ct).ConfigureAwait(false);
            await workspace.MoveAsync(batch, from, to, check => CheckAreaAsync(view.Stamp, check), ct).ConfigureAwait(false);
            return await ReconcileAsync(view, batch, ct).ConfigureAwait(false);
        }
        finally { writer.Release(); }
    }
}
