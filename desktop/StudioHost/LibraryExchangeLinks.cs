using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using static SceneTrove.StudioHost.LibraryExchange;

namespace SceneTrove.StudioHost;

// Removing a registration delegates to the existing scope owner. No deletion of assets or copies.
internal sealed class LibraryExchangeLinks(ManagedSession session)
{
    sealed record Pending(LinkReview Review, CatalogStamp Stamp, SourceItem Source, string SelectionHash, long Until);
    static string SelectionHash(object value) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value)));
    readonly SemaphoreSlim gate = new(1, 1);
    Pending? pending;
    string? done;

    public async Task<LinkReview> PreviewAsync(string id, bool restore, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            var item = (await session.Ports.Sources.SourcesAsync(ct)).Items.SingleOrDefault(s => s.SourceId == id)
                ?? throw new ReadFailure("not_available");
            var root = session.AllRoots().SingleOrDefault(r => r.Id == id);
            if (root == null || root.Linked == restore || item.Phase == "scanning") throw new ReadFailure("not_available");
            var snapshot = session.Catalog.Snapshot();
            var members = session.Catalog.Previous(id, true).Select(a => a.Id).ToHashSet();
            var decisions = session.Selections.Get();
            var review = new LinkReview(Token(), id, item.Name, root.Path, members.Count,
                decisions.Favorites.Count(r => members.Contains(r.AssetId)),
                decisions.Scenes.Count(s => s.Choices.Any(c => c.Asset is { } a && members.Contains(a.AssetId))), restore);
            pending = new(review, snapshot.Stamp, item, SelectionHash(decisions), Expires);
            return review;
        }
        finally { gate.Release(); }
    }

    public async Task ChangeAsync(string ticket, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (done != null && done == ticket) return;
            if (pending is not { } plan || plan.Review.Ticket != ticket || plan.Until <= Environment.TickCount64 ||
                session.Catalog.Snapshot().Stamp != plan.Stamp || SelectionHash(session.Selections.Get()) != plan.SelectionHash)
                throw new ReadFailure("stale_snapshot");
            pending = null;
            var owner = session.Ports.Sources;
            await owner.SetSourceAsync(plan.Source, plan.Review.Restore, ticket, ct);
            if (!plan.Review.Restore) { done = ticket; return; }
            var source = (await owner.SourcesAsync(ct)).Items.Single(s => s.SourceId == plan.Review.SourceId);
            var scan = await owner.StartScanAsync(source, Token(), ct);
            while (scan.Phase == "scanning") scan = await owner.AdvanceAsync(scan, false, ct);
            if (scan.Phase != "complete") throw new ReadFailure("scan_incomplete");
            while ((await owner.ParseAsync(scan.SourceId, scan.Revision, ct)).Completed != 0)
                ct.ThrowIfCancellationRequested();
            done = ticket;
        }
        finally { gate.Release(); }
    }
}
