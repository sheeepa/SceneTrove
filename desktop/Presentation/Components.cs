using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public bool CanManagePacks=>Local && !CanUseTargets && client is IComponents;
    public LocalPack[] PacksForInstall()=>
        CanManagePacks?((IComponents)client).ListPacks():throw new CoreError("CapabilityDenied",TextOf("此通道不支持组件管理。"));
    public async Task ApplyPackAsync(ComponentUpdate update,IProgress<ComponentProgress> progress,CancellationToken ct)
    {
        if(!CanManagePacks || client is not IComponents service)throw new CoreError("CapabilityDenied",TextOf("不能安装组件。"));
        if(Intelligence is {Accepted:false})throw new CoreError("CapabilityDenied",TextOf("请先在组件中启用所需功能。"));
        if(Scanning || Saving || BackingUp || ChangingProvider || PendingOperation!=null || CanSearch && (await ModelStatus()).Running)
            throw new CoreError("Busy",TextOf("请先完成当前任务，或暂停建库后再试。"));
        using var request=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);
        if(Intelligence is not {} smart || update.Action==PackAction.Verify)
        {
            await service.UpdatePackAsync(update,progress,request.Token);
            return;
        }
        var tracker=smart.Index;
        if(tracker.Transition || tracker.Checking || activity.ChangingIndex)
            throw new CoreError("Busy",TextOf("已有处理任务，请稍候。"));
        tracker.Transition=true;
        try
        {
            await service.UpdatePackAsync(update,progress,request.Token);
            // The on-disk operation has committed. Reconcile the session even when
            // the user closes the panel immediately after the slot changed.
            Invalidate();
            Filter=Filter with{Description=false,Without="",Mode="raw"};
            tracker.Manual();
            tracker.Ready=false;
            try {smart.RecordChoice(update.Role,update.Action!=PackAction.Disable);}
            finally
            {
                await smart.ActivateAsync(lifetime.Token,true);
                await ConnectAsync();
            }
            tracker.Queue(update.Action!=PackAction.Disable || update.Role!="Search");
        }
        finally{tracker.Transition=false;}
        await AdvanceAutomaticAsync();
    }
}
