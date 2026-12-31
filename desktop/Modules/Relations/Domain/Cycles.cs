using SceneTrove.Kernel;

namespace SceneTrove.Modules.Relations.Domain;

// Strongly connected components on the bounded visible subgraph only.
internal static class Cycles
{
    public static Dictionary<AssetReference, int> Components(
        Dictionary<AssetReference, HashSet<AssetReference>> graph)
    {
        var index = new Dictionary<AssetReference, int>();
        var low = new Dictionary<AssetReference, int>();
        var groups = new Dictionary<AssetReference, int>();
        var active = new Stack<AssetReference>();
        int order = 0;
        void Visit(AssetReference node)
        {
            index[node] = low[node] = order++;
            active.Push(node);
            foreach (var target in graph[node])
            {
                if (!index.ContainsKey(target))
                {
                    Visit(target);
                    low[node] = Math.Min(low[node], low[target]);
                }
                else if (!groups.ContainsKey(target)) low[node] = Math.Min(low[node], index[target]);
            }
            if (low[node] != index[node]) return;
            AssetReference member;
            do
            {
                member = active.Pop();
                groups.Add(member, index[node]);
            }
            while (member != node);
        }
        foreach (var node in graph.Keys)
            if (!index.ContainsKey(node)) Visit(node);
        return groups;
    }
}
