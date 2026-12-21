using Shijing.Contracts;
namespace Shijing.Client;

public sealed partial class CoreHost : ITargets,IEditorActivity
{
    public Task<EditorActivity> ReadActivityAsync(EditorPair peer,string sceneId,string revision,CancellationToken ct)=>
        Client.ReadActivityAsync(peer,sceneId,revision,ct);
    public Task<EditorPair> PairAsync(string targetId,string? handle,CancellationToken ct)=>Client.PairAsync(targetId,handle,ct);
    public Task<IsolatedList> ProjectsAsync(CancellationToken ct)=>Client.ProjectsAsync(ct);
    public Task<IsolatedTarget> NewProjectAsync(string operation,CancellationToken ct)=>Client.NewProjectAsync(operation,ct);
}
public sealed partial class CoreClient : ITargets,IEditorActivity
{
    public Task<EditorActivity> ReadActivityAsync(EditorPair peer,string sceneId,string revision,CancellationToken ct)=>
        Send<EditorActivity>("projects/activity",ct,_=>new{peer.TargetId,peer.Handle,sceneId,revision});
    public Task<EditorPair> PairAsync(string targetId,string? handle,CancellationToken ct)=>
        Send<EditorPair>("projects/pair",ct,_=>new{targetId,handle});
    public Task<IsolatedList> ProjectsAsync(CancellationToken ct)=>Send<IsolatedList>("projects/targets",ct);
    public Task<IsolatedTarget> NewProjectAsync(string operation,CancellationToken ct)=>
        Send<IsolatedTarget>("projects/targets",ct,_=>new{},operation);
}
