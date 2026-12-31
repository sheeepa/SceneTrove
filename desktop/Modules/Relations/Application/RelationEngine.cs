using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;
using SceneTrove.Modules.Relations.Domain;

namespace SceneTrove.Modules.Relations.Application;

public sealed class RelationEngine : IRelationEngine
{
    // Only fold explicit decisions whose original and actual matching representations are in this projection.
    // Never copy fields, permissions or a preferred revision into a member.
    public static ConfirmedRepresentations[] Confirmed(CatalogStamp stamp,long version,string? document,
        IReadOnlySet<AssetReference> matching)
    {
        if (document==null && version==0) return [];
        var decisions=RelationBook.Read(new(stamp,[],[],version,document));
        return new ManualLinks(decisions.Decisions).Confirmed(matching).ToArray();
    }

    public ConfirmedRepresentations[] Groups(RelationSnapshot source,IReadOnlySet<AssetReference> visible)=>
        Confirmed(source.Stamp,source.Version,source.Decisions,visible);

    public DependencyView Graph(RelationSnapshot source, AssetReference root, CancellationToken ct) =>
        new RelationIndex(source, ct).Describe(root, ct);

    public MatchFact[] FindPeers(RelationSnapshot source, AssetReference root, string query, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 256 || query.Any(char.IsControl))
            throw new ReadFailure("invalid_input");
        var index = new RelationIndex(source, ct);
        return index.Suggestions(index.Require(root), ct, query.Trim()).Take(RelationKeys.MaxPeers).ToArray();
    }

    public VersionImpact Compare(RelationSnapshot source, AssetReference first, AssetReference second, CancellationToken ct) =>
        new RelationIndex(source, ct).Compare(first, second, ct);

    public RegisteredDecision Decide(RelationSnapshot source, long version, string operation,
        AssetReference root, AssetReference other, string action,IReadOnlySet<PackKey>? allowed=null)
    {
        if (!RelationKeys.Token(operation) || version < 0) throw new ReadFailure("invalid_input");
        var index = new RelationIndex(source, default);
        index.Require(root);
        index.Require(other);
        var book = RelationBook.Read(source);
        var decision = new LinkDecision(operation, version, root, other, action);
        if (book.Decisions.FirstOrDefault(d => d.Operation == operation) is { } found)
        {
            if (found != decision) throw new ReadFailure("operation_mismatch");
            return new(source.Decisions!, true);
        }
        if (book.Copies.Any(c => c.Operation == operation)) throw new ReadFailure("operation_mismatch");
        if (source.Version != version) throw new ReadFailure("stale_snapshot");
        if (allowed!=null && (source.Packs==null || !allowed.IsSubsetOf(source.Packs))) throw new ReadFailure("not_available");
        index.Links.Check(decision,a=>index.Current.TryGetValue(a,out var file) && file.Online &&
            (allowed==null || allowed.Any(p=>p.SourceId==file.SourceId && p.PackId==file.PackId)));
        return new((book with { Decisions = [.. book.Decisions, decision] }).Serialize(), false);
    }

    public RepairLayout Plan(RelationSnapshot source, AssetReference root, Relocation[] choices, CancellationToken ct) =>
        new RelationIndex(source, ct).Plan(root, choices, ct);

    public RepairBatch[] Batches(RelationSnapshot source) => RelationBook.Read(source).Copies;

    public string Transition(RelationSnapshot source, RepairBatch next) =>
        RelationBook.Read(source).Transition(next, source.Stamp.LibraryId);
}
