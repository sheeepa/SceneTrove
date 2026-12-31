using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public enum ScanPace { Economy, Balanced, Performance }

internal enum WorkChange { Sources, Progress, Index, Backup, Automation, Receipt }
internal enum ScanPart { Files, Packages, Pictures, Finishing }

internal sealed record BatchView(string Operation,string? Source,ScanPart Part,int Count=0,int? Total=null,
    int Additions=0,int Problems=0,bool Saving=false)
{
    public string Title=>Part switch
    {
        ScanPart.Files=>TextOf("扫描文件"),
        ScanPart.Packages=>TextOf("解析资产"),
        ScanPart.Pictures=>TextOf("提取预览"),
        _=>TextOf("正在核对已保存的结果")
    };
    public string Summary=>Part switch
    {
        ScanPart.Files when Count==0=>TextOf("正在核对目录…"),
        ScanPart.Files=>Phrase($"已检查 {Count:N0} 项，更新 {Additions:N0} 项")+
            (Problems>0?Phrase($"，跳过 {Problems:N0} 项"):""),
        ScanPart.Finishing=>TextOf("正在刷新目录和物件，请稍候。"),
        _ when Total is {} total && total>=Count=>Phrase($"已核对 {Count:N0} / {total:N0} 份"),
        ScanPart.Pictures=>Phrase($"本次核对 {Count:N0} 份，新增 {Additions:N0} 张预览"),
        _=>Phrase($"本次核对 {Count:N0} 份")
    };
}

// Owned by one library session. No worker, queue or timer is created here.
public sealed class LibraryActivity
{
    internal event Action<WorkChange>? Changed;
    internal BatchView? Active {get;private set;}
    internal SearchState? Search {get;private set;}
    internal SourceItem[] Inventory {get;private set;}=[];
    internal DateTime SeenAt {get;private set;}
    internal DateTime InventoryAt {get;private set;}
    internal DateTime SearchAt {get;private set;}
    internal DateTime BackupAt {get;private set;}
    internal WorkTiming Rate {get;}=new();
    internal string? FailedSource {get;private set;}
    internal string? Problem {get;private set;}
    internal string? Backup {get;private set;}
    internal string? Profile {get;private set;}
    internal string? Instance {get;private set;}
    internal ScanPace Pace {get;set;}=ScanPace.Balanced;
    internal bool ChangingIndex {get;set;}
    internal bool Verifying {get;set;}
    internal bool Unconfirmed {get;private set;}
    internal Workspace.InFlight? Pending {get;private set;}
    internal void Receipt(Workspace.InFlight? pending,bool unconfirmed)
    {
        Pending=pending;
        Unconfirmed=unconfirmed;
        Changed?.Invoke(WorkChange.Receipt);
    }
    internal bool HoldAllowed
    {
        get;
        set {if(field==value)return;field=value;Changed?.Invoke(WorkChange.Automation);}
    }
    internal string Note
    {
        get;
        set {if(field==value)return;field=value;Changed?.Invoke(WorkChange.Automation);}
    }="";
    internal long InventorySerial,SearchSerial;
    long lastRead,lastStatus;
    TaskCompletionSource? finished;
    internal void Attach(Session session)
    {
        if(Profile!=null && Profile!=session.ProfileId)throw new InvalidOperationException();
        Profile=session.ProfileId;
        if(Instance==session.InstanceId)return;
        Instance=session.InstanceId;
        Inventory=[];
        Search=null;
        HoldAllowed=false;Note="";
        SearchAt=SeenAt=default;
        FailedSource=Problem=null;
        lastRead=++InventorySerial;
        lastStatus=++SearchSerial;
    }
    internal void Publish(long serial,SourceItem[] sources)
    {
        if(serial<lastRead)return;
        lastRead=serial;
        Inventory=sources;
        InventoryAt=DateTime.Now;
        Changed?.Invoke(WorkChange.Sources);
    }
    internal void Publish(long serial,SearchState status)
    {
        if(serial<lastStatus)return;
        lastStatus=serial;
        SearchAt=DateTime.Now;
        Search=status;
        var count=Workspace.IndexCounts(status);
        Rate.Sample(status.Running && status.Phase=="captions"?status.Operation+"/"+status.Phase:null,
            count.Count,count.Total,Environment.TickCount64);
        Changed?.Invoke(WorkChange.Index);
    }
    internal void Begin(BatchView view)
    {
        if(Active!=null || Backup!=null)throw new CoreError("Busy",TextOf("已有处理任务，请稍候。"));
        finished=new(TaskCreationOptions.RunContinuationsAsynchronously);
        FailedSource=Problem=null;
        Progress(view);
    }
    internal void Progress(BatchView view)
    {
        if(Active is {} current && current.Operation!=view.Operation)throw new InvalidOperationException();
        Active=view with {Saving=Active?.Saving==true || view.Saving};
        SeenAt=DateTime.Now;
        Changed?.Invoke(WorkChange.Progress);
    }
    internal void Pause()
    {
        if(Active is {Saving:false,Part:not ScanPart.Finishing} current)Progress(current with {Saving=true});
    }
    internal Task Wait()
    {
        var pending=finished?.Task??Task.CompletedTask;
        Pause();
        return pending;
    }
    internal void Failure(string reason)
    {
        FailedSource=Active?.Source;
        Problem=reason;
    }
    internal void End()
    {
        var signal=finished;
        Active=null;
        finished=null;
        SeenAt=DateTime.Now;
        Changed?.Invoke(WorkChange.Progress);
        signal?.TrySetResult();
    }
    internal void SetBackup(string? op)
    {
        Backup=op;
        BackupAt=DateTime.Now;
        Changed?.Invoke(WorkChange.Backup);
    }
}

public sealed partial class Workspace
{
    readonly LibraryActivity activity=shared??new();
    bool observing;
    bool reportedScan;
    public Workspace Companion()=>new(client,Intelligence,activity,reads,ports) { NumericChecks=NumericChecks, UseManagedChecks=UseManagedChecks };
    public bool Scanning=>activity.Active!=null;
    public ScanPace Pace
    {
        get=>activity.Pace;
        set=>activity.Pace=Enum.IsDefined(value)?value:throw new ArgumentOutOfRangeException(nameof(value));
    }

    // Only the gap between batches changes. Never alter selection, evidence or authorization.
    async Task YieldBatchAsync()
    {
        int delay=Pace switch {ScanPace.Economy=>100,ScanPace.Balanced=>16,_=>0};
        if(delay==0 || PauseRequested)await Task.Yield();
        else await Task.Delay(delay,lifetime.Token);
    }
    public bool PauseRequested=>activity.Active?.Saving==true;
    public string? ScanSource=>activity.Active?.Source;
    public string? ScanOperation=>activity.Active?.Operation;
    public string ScanStage=>activity.Active?.Title??"";
    public string ScanSummary=>activity.Active?.Summary??"";
    public bool CanPauseScan=>activity.Active is {Saving:false,Part:not ScanPart.Finishing};
    public bool BackingUp=>activity.Backup!=null;
    public SearchState? ObservedIndex=>activity.Search;
    public void PauseScan()=>activity.Pause();
    public Task PauseAndWaitAsync()=>activity.Wait();

    void ObserveWork(Session session)
    {
        activity.Attach(session);
        if(observing)return;
        observing=true;
        activity.Changed+=ActivityChanged;
    }
    void ActivityChanged(WorkChange kind)
    {
        if(disposed || !Online || connection.Current?.InstanceId!=activity.Instance)return;
        switch(kind)
        {
            case WorkChange.Sources:
                if(!Sources.SequenceEqual(activity.Inventory))Sources=activity.Inventory;
                break;
            case WorkChange.Progress:
                OnPropertyChanged(nameof(ScanSummary));
                if(Scanning!=reportedScan)
                {
                    reportedScan=Scanning;
                    OnPropertyChanged(nameof(Scanning));
                }
                break;
            case WorkChange.Index:
                OnPropertyChanged(nameof(ObservedIndex));
                break;
            case WorkChange.Backup: OnPropertyChanged(nameof(BackingUp));break;
            case WorkChange.Receipt:
                OnPropertyChanged(nameof(PendingOperation));
                if(activity.Unconfirmed)
                    FeedbackFor(FeedbackKind.Unknown,TextOf("上次写入结果待核对。已保留操作号，不会自动重发。"));
                else if(Feedback==FeedbackKind.Unknown && PendingOperation==null)
                    FeedbackFor(FeedbackKind.Completed,TextOf("已核对上次保存结果。"));
                return;
            case WorkChange.Automation:
                OnPropertyChanged(nameof(IntelligenceNote));
                OnPropertyChanged(nameof(CanHoldIndex));break;
        }
        OnPropertyChanged(nameof(Tasks));
    }
}
