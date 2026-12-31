using System.ComponentModel;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed class RelationViewModel(IRelationshipAccess service, AssetReference root) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private string notice = "";
    private readonly Stack<AssetReference> back = new();
    private readonly Dictionary<(AssetReference, string, string), AssetReference> chosen = [];
    private readonly HashSet<AssetReference> reachable = [];
    public RelationGraph? Current { get; private set; }
    public RelationGraph Graph => Current ?? throw new ReadFailure("not_available");
    public Dictionary<AssetReference, RelationNode> Nodes { get; private set; } = [];
    public RelationNode Root => Nodes[root];
    public AssetReference Focus { get; private set; }
    public bool CanGoBack => back.Count > 0;
    public RelationEdge[] Broken { get; private set; } = [];
    public RepairPreview? Preview { get; private set; }
    public RepairReceipt[] Receipts { get; private set; } = [];
    public RelationPeer[] Peers { get; private set; } = [];
    public string Filter { get; set; } = "";
    public string Heading => Current == null ? Say("资产关系", "Asset relationships") : Root.Name;
    public string FilePath => Current == null ? "" : Root.Origin is { } source ? source + "   /   " + Root.RelativePath : Root.RelativePath;
    public string Notice
    {
        get => notice;
        set { notice = value; PropertyChanged?.Invoke(this, new(nameof(Notice))); }
    }

    public async Task LoadAsync(CancellationToken ct)
    {
        var view = await service.GraphAsync(root, ct);
        ct.ThrowIfCancellationRequested();
        Current = view;
        Nodes = view.Nodes.ToDictionary(n => n.Asset);
        if (!Nodes.ContainsKey(root)) throw new ReadFailure("not_available");
        if (!Nodes.ContainsKey(Focus)) Focus = root;
        back.Clear();
        if (Focus != root) back.Push(root);
        var next = new Queue<AssetReference>();
        next.Enqueue(root);
        reachable.Clear();
        var children = view.Edges.ToLookup(e => e.From);
        while (next.TryDequeue(out var entry))
            if (reachable.Add(entry))
                foreach (var edge in children[entry])
                    if (edge.To is { } target) next.Enqueue(target);

        Broken = view.Edges.Where(e => reachable.Contains(e.From) && e.State != "resolved")
            .DistinctBy(e => (e.From, e.Role, e.TargetKey)).ToArray();
        foreach (var key in chosen.Keys.ToArray())
            if (!Broken.Any(e => (e.From, e.Role, e.TargetKey) == key && e.Candidates.Any(c => c.File.Asset == chosen[key])))
                chosen.Remove(key);
        Peers = view.Peers;
        Filter = "";
        Preview = null;
        PropertyChanged?.Invoke(this, new(nameof(Heading)));
        PropertyChanged?.Invoke(this, new(nameof(FilePath)));
    }

    public void Clear()
    {
        Current = null;
        Nodes.Clear();
        Preview = null;
        Peers = [];
        Broken = [];
        Receipts = [];
        chosen.Clear();
        back.Clear();
        PropertyChanged?.Invoke(this, new(nameof(Heading)));
        PropertyChanged?.Invoke(this, new(nameof(FilePath)));
    }

    public Task<ReferenceSummary> InspectAsync(CancellationToken ct)=>
        service is IReferenceReview review ? review.ReferencesAsync(Focus,Graph.Stamp,null,ct)
            :throw new ReadFailure("not_available");

    public void MoveTo(AssetReference item)
    {
        if (!Nodes.ContainsKey(item) || item == Focus) return;
        if (back.Count > 128) back.Clear();
        back.Push(Focus);
        Focus = item;
    }

    public void Back() { if (back.TryPop(out var item)) Focus = item; }

    public AssetReference? Selection(RelationEdge edge) => chosen.TryGetValue(
        (edge.From, edge.Role, edge.TargetKey), out var selected) ? selected : null;

    public void Choose(RelationEdge edge, AssetReference? selected)
    {
        Preview = null;
        var key = (edge.From, edge.Role, edge.TargetKey);
        if (selected is { } asset) chosen[key] = asset;
        else chosen.Remove(key);
    }

    public RelationNode[] RequiredFiles() => reachable.Select(a => Nodes[a])
        .Concat(Broken.SelectMany(e => e.Candidates.Where(c => c.File.Asset == Selection(e)).Select(c => c.File)))
        .DistinctBy(n => n.Asset).ToArray();

    public async Task InspectPlanAsync(CancellationToken ct)
    {
        var choices = chosen.Select(p => new RepairChoice(p.Key.Item1, p.Key.Item2, p.Key.Item3, p.Value)).ToArray();
        Preview = await service.PreviewRepairAsync(root, choices, ct);
    }

    public Task<RepairReceipt> PublishAsync(string operation, CancellationToken ct) =>
        service.PublishRepairAsync(operation, ct);
    public Task<RepairReceipt> MoveCopyAsync(string operation, bool restore, CancellationToken ct) =>
        service.MoveRepairAsync(operation, restore, ct);
    public async Task HistoryAsync(CancellationToken ct) =>
        Receipts = (await service.RepairHistoryAsync(ct)).Where(b => b.Root == root).ToArray();
    public async Task SearchAsync(string query, CancellationToken ct)
    {
        Filter = query;
        Peers = string.IsNullOrWhiteSpace(Filter) ? Graph.Peers : await service.FindPeersAsync(root, Filter, ct);
    }

    public Task<ReplacementImpact> CompareAsync(AssetReference other, bool historical, CancellationToken ct) =>
        historical ? service.CompareAsync(other, root, ct) : service.CompareAsync(root, other, ct);

    public async Task DecideAsync(AssetReference peer, string action, CancellationToken ct)
    {
        await service.DecideAsync(Graph, peer, action, Guid.NewGuid().ToString("N"), ct);
        await LoadAsync(ct);
    }
}
