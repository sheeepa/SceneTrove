using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;
using SceneTrove.Modules.Relations.Domain;

namespace SceneTrove.Modules.Relations.Application;

internal sealed partial class RelationIndex
{
    private sealed record Arc(AssetReference From, AssetReference? To, string Role, string Key, string State,
        string? Expected);

    private readonly RelationSnapshot source;
    private readonly Dictionary<AssetReference, RelationFact> all = [];
    public Dictionary<AssetReference, RelationFact> Current { get; } = [];
    public ManualLinks Links { get; }
    private readonly Dictionary<AssetReference, List<Arc>> outgoing = [];
    private readonly Dictionary<AssetReference, List<Arc>> incoming = [];
    private readonly HashSet<AssetReference> incomplete = [];
    private readonly ILookup<string, RelationFact> names;
    private readonly ILookup<string, RelationFact> hashes;

    public RelationIndex(RelationSnapshot snapshot, CancellationToken ct)
    {
        source = snapshot;
        Links = new(RelationBook.Read(snapshot).Decisions);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in snapshot.Items)
        {
            ct.ThrowIfCancellationRequested();
            if (item.Asset.LibraryId != snapshot.Stamp.LibraryId) continue;
            if (!all.TryAdd(item.Asset, item) || item.Current && !ids.Add(item.Asset.AssetId))
                throw new ReadFailure("stale_snapshot");
            if (!item.Current) continue;
            Current.Add(item.Asset, item);
            outgoing.Add(item.Asset, []);
            incoming.Add(item.Asset, []);
            if (item.Truncated) incomplete.Add(item.Asset);
        }
        names = Current.Values.ToLookup(f => RelationKeys.Leaf(f.RelativePath), StringComparer.OrdinalIgnoreCase);
        hashes = Current.Values.Where(f => RelationKeys.Digest(f.Sha256)).ToLookup(f => f.Sha256!, StringComparer.OrdinalIgnoreCase);

        foreach (var item in Current.Values)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var dependency in item.Dependencies)
            {
                var arc = Resolve(item, dependency);
                if (arc == null) { incomplete.Add(item.Asset); continue; }
                outgoing[item.Asset].Add(arc);
                if (arc.To is { } target) incoming[target].Add(arc);
            }
        }
    }

    public RelationFact Require(AssetReference asset)
    {
        if (Current.TryGetValue(asset, out var value)) return value;
        if (asset.LibraryId == source.Stamp.LibraryId && Current.Keys.Any(a => a.AssetId == asset.AssetId))
            throw new ReadFailure("stale_snapshot");
        throw new ReadFailure("not_available");
    }

    private Arc? Resolve(RelationFact owner, DependencyFact dependency)
    {
        var key = dependency.TargetKey;
        var role = dependency.Role;
        bool unreal = RelationKeys.Unreal(owner.RelativePath);
        if (string.IsNullOrWhiteSpace(role) || role.Length > 80 || role.Any(char.IsControl)) return null;
        if (unreal)
        {
            if (!key.StartsWith('/') || !RelationKeys.Safe(key[1..])) return null;
        }
        else if (!RelationKeys.Safe(key)) return null;

        if (dependency.State == "blocked") return null;
        if (dependency.Target is not { } target)
        {
            var state = !owner.Online ? "offline" : dependency.State switch
            {
                "missing" or "offline" or "ambiguous" => dependency.State,
                _ => "unverified"
            };
            return new(owner.Asset, null, role, key, state, dependency.ExpectedSha256);
        }
        if (!Current.TryGetValue(target, out var member) || member.SourceId != owner.SourceId) return null;
        if (unreal)
        {
            if (string.IsNullOrWhiteSpace(owner.Mount) || owner.Mount != member.Mount)
                return new(owner.Asset, null, role, key, "unverified", null);
        }
        else if (member.RelativePath != key) return null;
        if (!member.Online || !owner.Online)
            return new(owner.Asset, target, role, key, "offline", dependency.ExpectedSha256);
        string status = dependency.State == "resolved" &&
            (dependency.ExpectedSha256 == null || RelationKeys.Same(member.Sha256, dependency.ExpectedSha256))
            ? "resolved" : "unverified";
        return new(owner.Asset, target, role, key, status, dependency.ExpectedSha256);
    }

    private static bool CandidateAllowed(RelationFact choice, Arc arc) =>
        choice.Online && choice.Current && choice.CanCopy && !choice.Truncated &&
        choice.Bytes is > 0 and <= RelationKeys.MaxFile && RelationKeys.Digest(choice.Sha256) &&
        RelationKeys.Safe(choice.RelativePath) && RelationKeys.Reusable(arc.Key) &&
        RelationKeys.Extension(arc.Key) == RelationKeys.Extension(choice.RelativePath) &&
        (arc.Expected == null || RelationKeys.Same(choice.Sha256, arc.Expected));

    private IEnumerable<RecoveryOption> Candidates(Arc arc)
    {
        if (arc.State != "missing" || !RelationKeys.Reusable(arc.Key) ||
            RelationKeys.Unreal(Current[arc.From].RelativePath)) yield break;
        var raw = names[RelationKeys.Leaf(arc.Key)];
        if (RelationKeys.Digest(arc.Expected)) raw = hashes[arc.Expected!].Concat(raw);
        foreach (var candidate in raw.DistinctBy(v => v.Asset))
        {
            if (candidate.Asset == arc.From) continue;
            string evidence = RelationKeys.Same(candidate.Sha256, arc.Expected) ? "digest"
                : arc.Expected != null ? "digest_conflict" :
                candidate.PackId == Current[arc.From].PackId ? "same_pack_name" : "same_name";
            yield return new(candidate, evidence, CandidateAllowed(candidate, arc));
        }
    }

    public DependencyView Describe(AssetReference root, CancellationToken ct)
    {
        Require(root);
        var queue = new Queue<AssetReference>();
        var graph = new Dictionary<AssetReference, HashSet<AssetReference>> { [root] = [] };
        var arcs = new HashSet<Arc>();
        var warnings = new HashSet<string>(StringComparer.Ordinal) { "host_coverage_unknown" };
        bool truncated = source.Truncated;
        queue.Enqueue(root);
        while (queue.TryDequeue(out var id))
        {
            ct.ThrowIfCancellationRequested();
            if (incomplete.Contains(id)) truncated = true;
            if (!Current[id].Online) warnings.Add("offline");
            foreach (var edge in outgoing[id].Concat(incoming[id]))
            {
                if (arcs.Contains(edge)) continue;
                if (arcs.Count >= RelationKeys.MaxEdges) { truncated = true; break; }
                var other = edge.From == id ? edge.To : edge.From;
                if (other is { } opposite && !graph.ContainsKey(opposite))
                {
                    if (graph.Count >= RelationKeys.MaxNodes) { truncated = true; continue; }
                    graph.Add(opposite, []);
                    queue.Enqueue(opposite);
                }
                arcs.Add(edge);
                if (edge.To is { } destination && edge.State == "resolved") graph[edge.From].Add(destination);
                if (edge.State != "resolved") warnings.Add(edge.State);
                if (RelationKeys.Unreal(Current[edge.From].RelativePath)) warnings.Add("host_required");
            }
        }
        var groups = Cycles.Components(graph);
        var edges = new List<DependencyEdge>();
        foreach (var arc in arcs)
        {
            ct.ThrowIfCancellationRequested();
            bool cycle = arc.To is { } target && arc.State == "resolved" && groups[arc.From] == groups[target];
            if (cycle) warnings.Add("cycle");
            var candidates = Candidates(arc).Take(17).ToArray();
            if (candidates.Length > 16) truncated = true;
            if (candidates.Count(c => c.Allowed) > 1) warnings.Add("ambiguous");
            edges.Add(new(arc.From, arc.To, arc.Role, arc.Key, arc.State, cycle, candidates.Take(16).ToArray()));
        }
        var peers = Suggestions(Current[root], ct).Take(RelationKeys.MaxPeers + 1).ToArray();
        var history = History(Current[root]).Take(33).ToArray();
        var uses = Uses(root).Take(65).ToArray();
        if (peers.Length > RelationKeys.MaxPeers || history.Length > 32 || uses.Length > 64) truncated = true;
        if (truncated) warnings.Add("incomplete");
        return new(graph.Keys.Select(id => Current[id]).ToArray(), edges.ToArray(),
            peers.Take(RelationKeys.MaxPeers).ToArray(), history.Take(32).ToArray(), uses.Take(64).ToArray(),
            truncated, Links.UndoPeer(root, Current.ContainsKey), warnings.Order().ToArray());
    }
}
