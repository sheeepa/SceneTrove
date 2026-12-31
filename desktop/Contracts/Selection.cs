namespace SceneTrove.Contracts;

public sealed record Choice(string EntryId, string? AssetId, bool Chosen, string Note);
public sealed record Scene(string SceneId, string Title, string Note, string Revision, Choice[] Entries,bool ProjectFile=false);
public sealed record Desk(string EventSeq,string ScopeEpoch,string BasketRev,string FavoriteRev,string CorrectionRev,
    string[] Basket,int Unavailable,string[] Favorites,Dictionary<string,string> Corrections,Scene[] Scenes,string CatalogRev="0");
public sealed record Member(string AssetId,int Position);
public sealed record RevisionNote(string AssetId,string? Note,string? Form);
public sealed record Outcome(string Revision,string EventSeq,string[] Approved,bool Changed=true);
public abstract record Edit(string ExpectedRev)
{
    public sealed record Members(string Revision,string ScopeEpoch,string CatalogRev,string Shelf,bool Insert,Member[] MembersList)
        :Edit(Revision);
    public sealed record Annotations(string Revision,string ScopeEpoch,string CatalogRev,RevisionNote[] Items)
        :Edit(Revision);
    public sealed record Basket(string ExpectedRev,string[] Items) : Edit(ExpectedRev);
    public sealed record Favorite(string ExpectedRev,string AssetId,bool Selected) : Edit(ExpectedRev);
    public sealed record Correction(string ExpectedRev,string AssetId,string? Note,string? Form=null) : Edit(ExpectedRev);
    public sealed record FileDecision(string SceneId,string EntryId,string AssetId,string Revision):Edit("0");
    public sealed record Save(string ExpectedRev,string SceneId,string Title,string Note,Choice[] Entries, string? ScopeEpoch=null, string? CatalogRev=null) : Edit(ExpectedRev);
}
public interface ISelectionUpdates
{
    bool BasketReady {get;}
    bool BasketChanged(string version);
}

public interface ISelection
{
    Task<Desk> ReadAsync(CancellationToken ct);
    Task<Outcome> ChangeAsync(Edit edit,string operation,CancellationToken ct);
    Task<Outcome> LookupAsync(string operation,CancellationToken ct);
}
