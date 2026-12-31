using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.Modules.Relations.Application;

// Replay only explicit decisions, pinned to both revisions. Never infer a group from a name or digest.
internal sealed class ManualLinks
{
    private sealed class Group
    {
        public readonly Dictionary<AssetReference, string> Roles = [];
        public AssetReference? Preferred;
        public readonly List<(AssetReference First,AssetReference Second,string Role)> Edges=[];
    }

    private readonly Dictionary<AssetReference, Group> groups = [];
    private readonly HashSet<(AssetReference, AssetReference)> declined = [];
    private readonly LinkDecision? last;

    public ManualLinks(LinkDecision[] log)
    {
        for (int i = 0; i < log.Length; i++)
        {
            var entry = log[i];
            if (entry.Action == "undo") throw new ReadFailure("invalid_record");
            if (i + 1 < log.Length && log[i + 1] is { Action: "undo" } undo)
            {
                if (entry.Root != undo.Root || entry.Peer != undo.Peer) throw new ReadFailure("invalid_record");
                ++i;
                continue;
            }
            Apply(entry);
        }
        if (log.LastOrDefault() is { Action: not "undo" } action) last = action;
    }

    public IEnumerable<ConfirmedRepresentations> Confirmed(IReadOnlySet<AssetReference> visible)
    {
        foreach (var group in groups.Values.Distinct())
        {
            // A version may have its own representations. Only traverse explicitly confirmed identity edges,
            // never version history, derivation or a hidden bridge in a wider manual group.
            var links=group.Edges.Where(e=>e.Role is "same" or "representation")
                .Where(e=>visible.Contains(e.First) && visible.Contains(e.Second)).ToArray();
            var neighbors=links.SelectMany(e=>new[]{(e.First,e.Second),(e.Second,e.First)}).ToLookup(x=>x.Item1,x=>x.Item2);
            var seen=new HashSet<AssetReference>();
            foreach (var pair in links)
            {
                if (!seen.Add(pair.First)) continue;
                var members=new List<AssetReference>{pair.First};
                for(int i=0;i<members.Count;i++)
                    foreach(var next in neighbors[members[i]])
                        if(seen.Add(next)) members.Add(next);
                var preferred=group.Preferred is {} chosen && members.Contains(chosen)?chosen:pair.First;
                yield return new(pair.First,preferred,members.ToArray());
            }
        }
    }

    public AssetReference? UndoPeer(AssetReference root, Func<AssetReference, bool> visible) =>
        last != null && last.Root == root && visible(last.Peer) ? last.Peer : null;

    public (string? Link, bool Preferred, bool Declined) For(AssetReference root, AssetReference peer)
    {
        if (groups.TryGetValue(root, out var group) && group.Roles.ContainsKey(peer))
        {
            var direct=group.Edges.FirstOrDefault(e=>e.First==root && e.Second==peer || e.First==peer && e.Second==root);
            return (direct.Role??"related",group.Preferred==peer,false);
        }
        return (null, false, declined.Contains((root, peer)));
    }

    public void Check(LinkDecision entry, Func<AssetReference, bool> visible)
    {
        if (entry.Root.AssetId == entry.Peer.AssetId) throw new ReadFailure("invalid_input");
        foreach (var item in new[] { entry.Root, entry.Peer })
            if (!visible(item) || groups.TryGetValue(item, out var group) && !group.Roles.Keys.All(visible))
                throw new ReadFailure("not_available");
        if (entry.Action == "undo")
        {
            if (UndoPeer(entry.Root, visible) != entry.Peer) throw new ReadFailure("stale_snapshot");
        }
        else Apply(entry);
    }

    private void Apply(LinkDecision entry)
    {
        var first = entry.Root;
        var second = entry.Peer;
        groups.TryGetValue(first, out var a);
        groups.TryGetValue(second, out var b);
        var joined = a != null && a == b;
        switch (entry.Action)
        {
            case "version" or "representation" or "same" or "derived":
                if (a != null && b != null) throw new ReadFailure(joined ? "already_linked" : "group_conflict");
                var group = a ?? b ?? new Group();
                if (a == null && b == null)
                {
                    groups.Add(first, group);
                    group.Roles.Add(first, "original");
                    group.Preferred = first;
                }
                var member = b == null ? second : first;
                groups.Add(member, group);
                group.Roles.Add(member, entry.Action);
                group.Edges.Add((first,second,entry.Action));
                declined.Remove((first, second));
                declined.Remove((second, first));
                break;
            case "prefer" when joined:
                a!.Preferred = second;
                break;
            case "detach" when joined:
                groups.Remove(second);
                a!.Roles.Remove(second);
                a.Edges.RemoveAll(e=>e.First==second || e.Second==second);
                if (a.Preferred == second) a.Preferred = null;
                if (a.Roles.Count == 1) groups.Remove(a.Roles.Keys.Single());
                break;
            case "decline" when !joined:
                declined.Add((first, second));
                declined.Add((second, first));
                break;
            default:
                throw new ReadFailure("invalid_input");
        }
    }
}
