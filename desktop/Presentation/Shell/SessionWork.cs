using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.Presentation.Shell;

public sealed record PendingWork(string Name,string Status,string OnExit,int Count=1);

// Only the desktop presents the exit choice. Work is read from the same application
// services as the task view and the controlled client, never from an editor's UI.
public sealed partial class StudioShell
{
    int commands;
    public bool BackgroundPaused {get;private set;}
    bool leaving;
    TaskCompletionSource? quiet;
    void FinishedCommand()
    {
        if(commands==0 && !ticking)quiet?.TrySetResult();
    }

    public async Task<PendingWork[]> PendingAsync(bool includeCommands=true)
    {
        var index=Jobs==null?null:await Jobs.InspectAsync(default);
        List<PendingWork> list=[];
        string review=IsEnglish?"Wait for pending writes. Check receipts before retrying.":
            "等待正在进行的写入结束。重试前请核对回执。";
        string resume=IsEnglish?"Keep saved batches. Resume from the task list.":"保留已保存批次，可从任务中心继续。";
        string running=IsEnglish?"In progress":"进行中";
        if(Desk.Scanning)list.Add(new(Desk.ScanStage,Desk.ScanSummary,resume));
        if(Desk.BackingUp)list.Add(new(IsEnglish?"Library backup":"资料库备份",running,review));
        if(Desk.Saving || Desk.PendingOperation!=null)
            list.Add(new(IsEnglish?"Library change":"资料库变更",Desk.Saving?running:
                IsEnglish?"Awaiting verification":"等待核对",review));
        if(Tasks.Busy)list.Add(new(Tasks.Summary,running,review));
        if(Loading)list.Add(new(IsEnglish?"Search":"查找",running,
            IsEnglish?"The current query will stop.":"将停止当前查询。"));
        if(includeCommands && list.Count==0 && commands>0)
            list.Add(new(IsEnglish?"Desktop operation":"桌面操作",running,review,commands));
        if(index is {State:"running" or "queued" or "paused"})
        {
            string detail=index.State switch
            {
                "paused"=>IsEnglish?"Paused":"已暂停",
                "queued"=>IsEnglish?"Queued":"等待中",
                _ when index.Progress is {Total:>0} p=>$"{p.Done:N0} / {p.Total:N0}",
                _=>running
            };
            list.Add(new(IsEnglish?"Local index":"本机索引",detail,
                IsEnglish?"Keep completed batches. Continue in Offline models.":"保留已完成批次，可在离线模型中继续。"));
        }
        foreach(var item in Desk.Sources.Where(x=>x.State=="active" && x.CanContinue && x.SourceId!=Desk.ScanSource))
            list.Add(new(item.Name,IsEnglish?"Scan paused":"扫描待续",resume));
        if(Access is IClientWork {ActiveRequests:>0} client)
        {
            int count=client.ActiveRequests;
            if(count>0)list.Add(new(IsEnglish?"Paired requests":"已配对客户端请求",
                count.ToString("N0")+"   "+running,review,count));
        }
        return [..list];
    }

    // Called only after the user chooses exit, or after the idle admission check.
    public async Task FinishWorkAsync()
    {
        leaving=true;
        Access.Disable();
        CancelSearch();
        var work=Tasks.StopAsync();
        if(Desk.Scanning)await Desk.PauseAndWaitAsync();
        await work;
        if(commands>0 || ticking)
        {
            quiet??=new(TaskCreationOptions.RunContinuationsAsynchronously);
            await quiet.Task;
        }
    }

    public async Task HoldBackgroundAsync()
    {
        if(leaving)throw new ReadFailure("not_available");
        BackgroundPaused=true;
        var index=Jobs==null?null:await Jobs.InspectAsync(default);
        if(Desk.CanPauseScan)Desk.PauseScan();
        if(Jobs!=null && index is {State:"running" or "queued"})
            await Jobs.ControlAsync("pause",index,default);
        if(Desk.Scanning)await Desk.PauseAndWaitAsync();
    }

    public async Task ContinueBackgroundAsync()
    {
        if(leaving)throw new ReadFailure("not_available");
        BackgroundPaused=false;
        await Desk.LoadSourcesAsync();
        var paused=Desk.Sources.Where(s=>s.State=="active" && s.CanContinue)
            .Select(s=>(s.SourceId,s.Revision,s.Phase)).ToArray();
        foreach(var (id,revision,phase) in paused)
        {
            if(leaving || Desk.Scanning)return;
            var current=Desk.Sources.SingleOrDefault(s=>s.SourceId==id && s.Revision==revision &&
                s.Phase==phase && s.State=="active" && s.CanContinue);
            if(current==null)throw new ReadFailure("stale_snapshot");
            await Desk.ResumeSourceAsync(current);
            if(Desk.Sources.Any(s=>s.SourceId==id && s.CanContinue))return;
        }
        if(!leaving && Jobs!=null && await Jobs.InspectAsync(default) is {State:"paused"} plan)
            await Jobs.ControlAsync("resume",plan,default);
    }
}
