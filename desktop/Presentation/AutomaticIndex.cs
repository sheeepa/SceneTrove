using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

// One coordinator per library session. The managed index publishes approved generations.
// A later scan can supersede an in-flight build. Repeated polls never resubmit a failed command.
internal sealed class AutomaticIndex
{
    public bool Checking {get;set;}
    public bool Observing {get;set;}=true;
    public bool Requested {get;set;}
    public string? DeferOperation {get;set;}
    public int BusyRetries {get;set;}
    public bool Transition {get;set;}
    public bool Ready {get;set;}
    public int Scans {get;set;}
    public long Serial {get;private set;}
    public DateTime RetryAt {get;set;}
    public string Message {get;set;}="";
    public void Queue(bool request)
    {
        Observing=true;
        Requested|=request;
        RetryAt=DateTime.MinValue;
        Serial++;
    }
    public void Manual()
    {
        Requested=false;
        DeferOperation=null;
        BusyRetries=0;
        Queue(false);
    }
}

public sealed partial class Workspace
{
    public bool CanHoldIndex { get=>activity.HoldAllowed; private set=>activity.HoldAllowed=value; }
    public async Task HoldIndexAsync()
    {
        if(!CanSearch || !CanHoldIndex)return;
        await PauseObservedAsync(ObservedIndex);
    }
    public async Task PauseObservedAsync(SearchState? expected)
    {
        if(expected==null || !CanSearch)return;
        var fresh=await ModelStatus();
        if(fresh.Operation!=expected.Operation || fresh.Running!=expected.Running)
            throw new CoreError("RevisionConflict",TextOf("任务已变化，请核对最新进度。"));
        if(fresh.Running)
        {
            if(fresh.Phase is "activating" or "pausing")return;
            await ModelStatus("pause",expectedOperation:fresh.Operation);
        }
        else if(CanHoldIndex && AutomaticEnabled)SetAutomatic(false);
        else return;
        CanHoldIndex=false;
        await AdvanceAutomaticAsync();
    }
    public async Task ResumeIndexAsync(SearchState prior)
    {
        var latest=await ModelStatus();
        if(latest.Operation!=prior.Operation || latest.Running || latest.Saved!=prior.Saved ||
           latest.Saved is not {Config:1 or 17} saved || Scanning || BackingUp || ChangingProvider)
            throw new CoreError("RevisionConflict",TextOf("任务已变化，请核对最新进度。"));
        await LoadSourcesAsync();
        if(Sources.Any(s=>s.CanContinue || s.Phase=="scanning") ||
           Intelligence!=null && !Intelligence.Options.Permits(saved.Config) ||
           saved.Source!=null && !Sources.Any(s=>s.State=="active" && s.SourceId==saved.Source))
            throw new CoreError("Blocked",TextOf("请先核对来源，完成未处理的目录。"));
        if(Intelligence?.EditorBusy()==true || CanManagePacks && (Storage() is not {} space || space.Free<(80L<<30)+(64L<<20)))
            throw new CoreError("Busy",TextOf("请等编辑器和编译任务结束，并保留 80 GiB 工作空间。"));
        if(ObservedIndex?.Operation!=latest.Operation || ObservedIndex.Saved!=saved || Scanning)
            throw new CoreError("RevisionConflict",TextOf("任务已变化，请核对最新进度。"));
        await ModelStatus("build",saved.Config,saved.Source);
        await AdvanceAutomaticAsync();
    }

    public string IntelligenceNote { get=>activity.Note; private set=>activity.Note=value; }
    public bool ChangingProvider=>Intelligence?.Index.Transition==true;
    public bool AutomaticEnabled=>Intelligence is {Accepted:true,Options.Automatic:true};

    public async Task ActivateSmartAsync()
    {
        if(Intelligence is not {Accepted:true} smart || Scanning || BackingUp || Saving || ChangingProvider)return;
        smart.Index.Transition=true;
        try
        {
            Invalidate();
            await smart.ActivateAsync(lifetime.Token);
            await ConnectAsync();
            if(CanSearch)
            {
                Notify(TextOf("智能组件已就绪。链接素材目录后将自动建立索引。"));
                smart.Index.Queue(true);
            }
            else Notify(TextOf("智能搜索尚未启用，请先使用名称搜索。"));
        }
        finally{smart.Index.Transition=false;}
        await AdvanceAutomaticAsync();
    }

    public void ChooseSearch(bool enabled,string mode="fast",string without="")
    {
        SearchMode(enabled,mode,without);
        if(Intelligence is not {Accepted:true} smart)return;
        smart.Update(smart.Options with{Descriptions=enabled,Ranking=enabled?mode:smart.Options.Ranking});
        if(smart.PreferenceError)Notify(TextOf("本次设置仅在当前会话生效。"));
    }
    public void SetAutomatic(bool enabled)
    {
        if(Intelligence is not {Accepted:true} smart)return;
        smart.Update(smart.Options with{Automatic=enabled,PendingCpu=null});
        smart.Index.Manual();
        if(enabled)smart.Index.Queue(true);
        if(smart.PreferenceError)Notify(TextOf("本次设置仅在当前会话生效。"));
    }

    void ManualCommand(string command,int? config,string? source)
    {
        if(Intelligence is not {Accepted:true} smart)return;
        smart.Index.Manual();
        var options=smart.Options with{PendingCpu=null};
        if(command=="rollback")smart.Update(options with{Automatic=false});
        if(command=="disable")smart.Update(options with{Automatic=false,Descriptions=false});
        if(command=="build" && config is 1 or 17 or 33 or 49)
            smart.Update(options with{Recipe=config.Value,Automatic=source==null && options.Automatic});
        if(command=="pause")smart.Update(options with{Automatic=false});
    }

    void ScanningChanged(bool starting,bool completed=false)
    {
        if(Intelligence is not {Accepted:true} smart)return;
        var state=smart.Index;
        state.Scans+=starting?1:-1;
        if(completed){state.BusyRetries=0;state.Queue(true);}
        else if(!starting)state.Queue(false);
    }

    void ApplyDefault(SmartEdition smart)
    {
        var state=smart.Index;
        IntelligenceNote=state.Message;
        if(!CanSearch || HasPicture)return;
        bool use=smart.Options.Descriptions && state.Ready;
        if(UseSemantic!=use)SearchMode(use,smart.Options.Ranking);
    }

    public async Task AdvanceAutomaticAsync()
    {
        if(Intelligence is not {Accepted:true} smart || !Online || disposed || ChangingProvider)return;
        var index=smart.Index;
        if(!CanSearch)
        {
            IntelligenceNote=TextOf("智能检索组件未启用。按名称查找，或在「离线组件」中核对。");
            return;
        }
        if(index.Checking || activity.ChangingIndex || index.Scans>0 || Scanning || Saving || BackingUp || smart.Busy)return;
        if(!index.Observing || DateTime.UtcNow<index.RetryAt){ApplyDefault(smart);return;}
        long generation=sessionEpoch;
        long serial=index.Serial;
        bool Valid()=>!disposed && Online && !ChangingProvider && sessionEpoch==generation &&
                      serial==index.Serial && index.Scans==0;
        index.Checking=true;
        try
        {
            var state=await ModelStatus();
            if(!Valid())return;
            CanHoldIndex=state.Running && state.Phase is not ("activating" or "pausing");
            bool becameReady=state.Active.HasValue && !index.Ready;
            index.Ready=state.Active.HasValue;
            if(state.Running)
            {
                index.Message=ActivityText(state);
                return;
            }
            index.Observing=false;
            // Granting captions never puts caption generation on the first-use path.
            // The user can query the complete base while its descriptions are added.
            var enhance=smart.Options is {Caption:true,Automatic:true,Recipe:17 or 49} &&
                state is {Active:1 or 33,Phase:"ready",Partial:false,CanCaption:true,Saved:null};
            if(enhance)index.Requested=true;
            if(!enhance && index.Ready && state.Phase=="ready" && state.Saved==null)
            {
                index.Requested=false;
                index.BusyRetries=0;
                index.DeferOperation=null;
                if(smart.Options.PendingCpu!=null)smart.Update(smart.Options with{PendingCpu=null});
                index.Message="";
                if(becameReady && smart.Options.Descriptions && Filter.Name.Length==0)
                    Notify(TextOf("智能搜索已就绪。输入中文或英文描述即可查找。"));
                return;
            }
            if(!smart.Options.Automatic || state.Phase=="disabled" && !index.Requested)
            {
                index.Requested=false;
                index.Message=state.Phase=="paused"?TextOf("已暂停自动建库。可在「智能搜索」中继续。"):"";
                if(state.Partial)index.Message=SearchCoverage(state)+"  "+index.Message;
                return;
            }
            if(Sources.Any(s=>s.CanContinue || s.State=="active" && s.Phase=="scanning") ||
               !Sources.Any(s=>s.State=="active" && s.Phase=="complete"))
            {
                index.Requested=false;
                index.Message="";
                return;
            }
            var checkpoint=smart.Options.PendingCpu;
            var canResume=AutomaticResume(smart.Options,state);
            if(canResume && state.Phase=="paused" && index.DeferOperation!=state.Operation)
            {
                // The editor can start mid-batch. Keep explicit pauses and GPU work manual.
                // A persistent resource fault must not spin up a worker every timer tick.
                if(index.BusyRetries>=2 && !smart.EditorBusy())
                {
                    index.Message=TextOf("资源仍不足，请检查磁盘、内存和编辑器状态后手动继续。");
                    return;
                }
                index.DeferOperation=state.Operation;
                CanHoldIndex=true;
                index.Observing=true;
                index.RetryAt=DateTime.UtcNow.AddSeconds(12);
                index.Message=TextOf("后台建库已让出资源。空闲后将从保存点继续。");
                return;
            }
            if(!canResume && (state.Saved!=null || !index.Requested && state.Phase is not ("idle" or "stale")))
            {
                index.Message=(state.Partial?SearchCoverage(state)+"  ·  ":"")+SearchStep(state);
                return;
            }
            if(Storage() is not {} disk || disk.Free<(80L<<30)+(64L<<20))
            {
                index.Message=TextOf("建库需保留 80 GiB。可按名称查找，腾出空间后在「智能搜索」中继续。");
                return;
            }
            if(smart.EditorBusy())
            {
                index.Observing=true;
                index.BusyRetries=0;
                index.RetryAt=DateTime.UtcNow.AddSeconds(8);
                CanHoldIndex=true;
                index.Message=TextOf("正在等待 UE 和编译任务结束。现在可以按名称查找。");
                return;
            }
            if(!Valid())return;
            int recipe=canResume?checkpoint!.Value:smart.Options.Recipe;
            if(canResume)index.BusyRetries++;
            if(!state.CanCaption || !smart.Options.Caption || !state.Active.HasValue || state.Partial)recipe&=~16;
            if(!state.Acceleration || !smart.Options.Accelerator)recipe&=~32;
            index.Requested=false;
            index.Observing=true;
            index.Message=enhance?TextOf("正在补充图片说明，仍可使用智能搜索。"):TextOf("正在准备智能索引，期间可按名称搜索。");
            var result=await ModelStatus("build",recipe,automatic:true);
            if(Valid())
            {
                int? pending=(recipe is 1 or 17)?recipe:null;
                if(pending!=smart.Options.PendingCpu)smart.Update(smart.Options with{PendingCpu=pending});
                CanHoldIndex=result.Running && result.Phase is not ("pausing" or "activating");
                if(result.Running)index.Message=ActivityText(result);
            }
        }
        catch(OperationCanceledException){}
        catch(Exception e) when(e is CoreError or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            if(!Valid())return;
            index.Observing=index.Requested=false;
            index.Message=TextOf("自动建库未完成。可按名称搜索，在「智能搜索」中查看并重试。");
        }
        finally
        {
            index.Checking=false;
            if(Valid())ApplyDefault(smart);
        }
    }

    public static bool AutomaticResume(SmartOptions options,SearchState status)=>
        options is {Consent:SmartConsent.Enabled,Automatic:true,PendingCpu:1 or 17} &&
        status.Saved is {Source:null} checkpoint && checkpoint.Config==options.PendingCpu && options.Permits(checkpoint.Config) &&
        !status.Running && (status.Active==null || status.Partial ||
            status.Active is 1 or 33 && checkpoint.Config==17 && status.CanCaption) &&
        (status is {Phase:"paused",Fault:"Busy"} or {Phase:"paused",Purpose:"reopen",Partial:true,Fault:null} or
                   {Phase:"ready",Purpose:"reopen",Active:1 or 33,Saved.Config:17} or {Phase:"idle",Fault:null} or
                   {Phase:"stale"} or {Phase:"failed",Fault:"RevisionConflict"});

    static string ActivityText(SearchState data)
    {
        var stage=SearchStep(data);
        var count=IndexCounts(data);
        var progress=count.Total>0?$"   {count.Count:N0} / {count.Total:N0}":"";
        if(data.Partial)return SearchCoverage(data)+"  ·  "+stage;
        if(data.Active.HasValue && data.Phase=="captions")
            return TextOf("正在补充图片说明，仍可使用智能搜索。")+progress;
        return stage+progress+(data.Active.HasValue?"":TextOf("    ·    建库期间可按名称查找"));
    }
}
