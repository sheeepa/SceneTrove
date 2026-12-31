using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.Presentation.Shell;

public sealed partial class StudioTasks : ObservableObject
{
    CancellationTokenSource? active;
    TaskCompletionSource? done;
    bool stopping;
    [ObservableProperty] public partial bool Busy { get; private set; }
    [ObservableProperty] public partial string Summary { get; private set; } = "";

    public void Report(ModelProgress step)
    {
        string phase = step.Step switch
        {
            "verify" => IsEnglish?"Verifying":"核对组件",
            "captions" => IsEnglish?"Describing images":"图片描述",
            "documents" => IsEnglish?"Indexing text":"文字索引",
            "pictures" => IsEnglish?"Indexing images":"图片索引",
            _=>step.Step
        };
        if (Busy) Summary = step.Total>0 ? $"{phase}    {step.Done:N0} / {step.Total:N0}" : phase;
    }

    public async Task RunAsync(string label,Func<CancellationToken,Task> task)
    {
        if (stopping || active!=null) throw new ReadFailure("busy");
        using var cancel=new CancellationTokenSource();
        active=cancel;
        var thisRun=done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        Busy=true;
        Summary=label;
        try { await task(cancel.Token); }
        finally { active=null; Busy=false; thisRun.TrySetResult(); }
    }

    public void Cancel() => active?.Cancel();
    public Task StopAsync() { stopping=true; Cancel(); return done?.Task??Task.CompletedTask; }
}
