using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.UseCases;

public sealed partial class RelationService(ILibraryVersion library, IRelationSource source,
    IRelationEngine engine, IRepairWorkspace workspace, IFormatInspector inspector, TimeProvider clock)
    : IRelationshipAccess,IReferenceReview
{
    private IRelationEngine Decisions=>engine;
    private readonly SemaphoreSlim writer = new(1, 1);

    private async Task<RelationSnapshot> ReadAsync(CancellationToken ct)
    {
        var stamp = await library.VersionAsync(ct).ConfigureAwait(false);
        var view = await source.ReadAsync(stamp, ct).ConfigureAwait(false);
        if (view.Stamp != stamp || view.Version < 0) throw new ReadFailure("stale_snapshot");
        return view;
    }

    private async Task CheckAsync(CatalogStamp stamp, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var current = await library.VersionAsync(ct).ConfigureAwait(false);
        if (current.LibraryId != stamp.LibraryId || current.InstanceId != stamp.InstanceId ||
            current.ScopeEpoch != stamp.ScopeEpoch) throw new ReadFailure("not_available");
        if (current.CatalogRev != stamp.CatalogRev) throw new ReadFailure("stale_snapshot");
        ct.ThrowIfCancellationRequested();
    }

    private static RelationNode Node(RelationFact file) => new(file.Asset, file.Name, file.RelativePath,
        file.Kind, file.Format, file.PackId, file.Online, file.CanCopy, file.Origin);
    private static RelationUsage Usage(RelationUse use) => new(use.Asset, use.Key, use.Kind, use.Label, use.Verified, use.Chosen);

    public async Task<RelationGraph> GraphAsync(AssetReference root, CancellationToken ct)
    {
        var view = await ReadAsync(ct).ConfigureAwait(false);
        var graph = engine.Graph(view, root, ct);
        var result = new RelationGraph(view.Stamp, view.Version, root, graph.Nodes.Select(Node).ToArray(),
            graph.Edges.Select(e => new RelationEdge(e.From, e.To, e.Role, e.TargetKey, e.State, e.Cycle,
                e.Candidates.Select(c => new RepairCandidate(Node(c.File), c.Evidence, c.Allowed)).ToArray())).ToArray(),
            graph.Peers.Select(p => new RelationPeer(Node(p.File), p.Evidence, p.SameInputs, p.Link,
                p.Preferred, p.Declined)).ToArray(),
            graph.History.Select(h => new RelationRevision(h.File.Asset, h.File.Current, h.File.Format,
                h.File.Bytes, h.SameMain, h.SameInputs)).ToArray(),
            graph.Uses.Select(Usage).ToArray(), graph.Truncated, graph.UndoPeer, graph.Warnings);
        await CheckAsync(view.Stamp, ct).ConfigureAwait(false);
        return result;
    }

    public async Task<RelationPeer[]> FindPeersAsync(AssetReference root, string query, CancellationToken ct)
    {
        var view = await ReadAsync(ct).ConfigureAwait(false);
        var peers = engine.FindPeers(view, root, query, ct).Select(p => new RelationPeer(Node(p.File),
            p.Evidence, p.SameInputs, p.Link, p.Preferred, p.Declined)).ToArray();
        await CheckAsync(view.Stamp, ct).ConfigureAwait(false);
        return peers;
    }

    public async Task<ReplacementImpact> CompareAsync(AssetReference original, AssetReference candidate, CancellationToken ct)
    {
        var view = await ReadAsync(ct).ConfigureAwait(false);
        var impact = engine.Compare(view, original, candidate, ct);
        var result = new ReplacementImpact(original, candidate, impact.Relationship,
            impact.Changes.Select(c => new VersionDifference(c.Field, c.Before, c.After, c.State)).ToArray(),
            impact.Consumers.Select(Node).ToArray(), impact.Uses.Select(Usage).ToArray(), impact.Warnings);
        await CheckAsync(view.Stamp, ct).ConfigureAwait(false);
        return result;
    }

    public async Task<long> DecideAsync(RelationGraph current, AssetReference peer, string action,
        string operation, CancellationToken ct)
    {
        await writer.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var view = await ReadAsync(ct).ConfigureAwait(false);
            if (current.Stamp.LibraryId!=view.Stamp.LibraryId || current.Stamp.InstanceId!=view.Stamp.InstanceId ||
                current.Stamp.ScopeEpoch!=view.Stamp.ScopeEpoch) throw new ReadFailure("stale_snapshot");
            var change = engine.Decide(view, current.Version, operation, current.Root, peer, action);
            await CheckAsync(view.Stamp, ct).ConfigureAwait(false);
            if (change.Replayed) return current.Version + 1;
            if (current.Stamp!=view.Stamp) throw new ReadFailure("stale_snapshot");
            return await source.CommitAsync(view.Stamp, view.Version, operation, change.Document, ct).ConfigureAwait(false);
        }
        finally { writer.Release(); }
    }
}
