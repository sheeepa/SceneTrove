using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public async Task<EditorActivity> ReadEditorAsync(Scene scene,EditorPair peer)
    {
        if(!CanVerify || client is not IEditorActivity observer)
            throw new CoreError("CapabilityDenied",TextOf("当前版本不支持受限状态核对。"));
        var before=sessionEpoch;
        var state=await observer.ReadActivityAsync(peer,scene.SceneId,scene.Revision,lifetime.Token);
        if(!Online || before!=sessionEpoch || state.SceneId!=scene.SceneId ||
            state.Revision!=scene.Revision || state.TargetId!=peer.TargetId ||
            state.Loaded<0 || state.Loaded>state.Count || state.Count<1 ||
            state.Dirty.Length>state.Loaded || state.NewlyLoaded.Length>state.Loaded ||
            state.WriteAllowed || state.Exclusive ||
            Desk?.Scenes.SingleOrDefault(x=>x.SceneId==scene.SceneId)?.Revision!=state.Revision)
            throw new CoreError("RevisionConflict",TextOf("编辑器或方案版本已变化，请重新配对。"));
        return state;
    }
    public async Task<EditorPair> PairEditorAsync(IsolatedTarget target,EditorPair? previous=null)
    {
        if(!CanUseTargets || client is not ITargets service || target.State!="editor" ||
            previous!=null && previous.TargetId!=target.TargetId)
            throw new CoreError("CapabilityDenied",TextOf("请刷新目标并核对正在运行的隔离编辑器。"));
        var generation=sessionEpoch;
        var reply=await service.PairAsync(target.TargetId,previous?.Handle,lifetime.Token);
        if(generation!=sessionEpoch || !Online || reply.TargetId!=target.TargetId || reply.Major!=1 ||
            reply.Pid<=0 || !ulong.TryParse(reply.Started,out var time) || time==0 ||
            reply.Handle.Length!=36 || previous!=null && reply!=previous)
            throw new CoreError("CapabilityDenied",TextOf("编辑器身份已变化，请重新配对。"));
        return reply;
    }
    public bool CanUseTargets => Local && client is ITargets && connection.Current!.Capabilities.Contains("isolatedProjects");
    public async Task<(IsolatedTarget[] Items,string? Created)> TargetsAsync(bool create)
    {
        if(!CanUseTargets || client is not ITargets service)
            throw new CoreError("CapabilityDenied",TextOf("此版本仅支持静态预查。"));
        var generation=sessionEpoch;
        var chosen=create?await service.NewProjectAsync(Guid.NewGuid().ToString("N"),lifetime.Token):null;
        var targets=(await service.ProjectsAsync(lifetime.Token)).Targets;
        if(!Online || generation!=sessionEpoch || targets.Select(x=>x.TargetId).Distinct().Count()!=targets.Length ||
            targets.Any(t=>t.TargetId.Length!=10 || !t.TargetId.All(char.IsAsciiHexDigit) ||
              t.State=="closed" && (t.Content==null || t.Engine!="5.9" || t.Descriptor==null || t.Identity?.Length!=64)) ||
            chosen!=null && !targets.Any(t=>t.TargetId==chosen.TargetId && t.Identity==chosen.Identity))
            throw new CoreError("RevisionConflict",TextOf("目标登记信息已变化，请刷新。"));
        return (targets.Where(t=>!t.Rehearsal).ToArray(),chosen?.TargetId);
    }
}
