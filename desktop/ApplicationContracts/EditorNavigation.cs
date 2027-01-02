using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

// Project identifiers are scoped to a live, explicitly paired Bridge session.
// Only the desktop may choose an exchange directory. No method imports an asset.
public sealed record EditorProject(string Id,string Name,string Hint);
public sealed record EditorMatch(AssetReference Asset,PackKey Pack,bool Entry);
public sealed record EditorScope(EditorProject Project,CatalogStamp Stamp,EditorMatch[] Members);
public sealed record EditorFocus(string Session,string Request,AssetReference Asset,PackKey Pack,bool ShowPack);

public interface IEditorNavigation
{
    bool Listening {get;}
    void Watch(string directory);
    void StopWatching();
    Task<EditorProject[]> ConnectedAsync(CancellationToken ct);
    Task<EditorScope> ScopeAsync(string session,PackKey[]? allowed,CancellationToken ct);
    Task LocateAsync(string session,AssetReference[] items,PackKey[]? allowed,Func<CancellationToken,Task> verify,CancellationToken ct);
    Task<EditorFocus?> IncomingAsync(CancellationToken ct);
    void Acknowledge(EditorFocus focus,bool accepted);
    void Check(string session);
}
