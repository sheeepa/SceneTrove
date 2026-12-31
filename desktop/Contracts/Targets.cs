namespace SceneTrove.Contracts;

public sealed record IsolatedTarget(string TargetId,string State,string Reason,string? Descriptor=null,
    string? Identity=null,string? Name=null,string? Engine=null,string? Hash=null,string? Content=null,
    string[]? Modules=null,Dictionary<string,bool>? Plugins=null,bool Rehearsal=false)
{
    public string Label=>$"UE {Engine??"待核对"}   ·   {TargetId}   ·   {(State=="closed"?"工程已关闭":"需核对")}";
}
public sealed record IsolatedList(IsolatedTarget[] Targets);
public sealed record EditorPair(string TargetId,string Handle,int Pid,string Started,int Major);
public sealed record EditorActivity(string TargetId,string SceneId,string Revision,int Count,int Loaded,
    string[] Dirty,string[] NewlyLoaded,string[] Conflicts,bool Exclusive,bool WriteAllowed);
public interface IEditorActivity
{
    Task<EditorActivity> ReadActivityAsync(EditorPair peer,string sceneId,string revision,CancellationToken ct);
}
public interface ITargets
{
    Task<EditorPair> PairAsync(string targetId,string? handle,CancellationToken ct);
    Task<IsolatedList> ProjectsAsync(CancellationToken ct);
    Task<IsolatedTarget> NewProjectAsync(string operation,CancellationToken ct);
}
