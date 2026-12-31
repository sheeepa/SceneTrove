using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.UseCases;

public sealed class IndexSchedule(IJobJournal journal, ILibraryVersion library, IModelCenter models,
    Func<bool> ready) : IBackgroundJobs, IAsyncDisposable
{
    readonly Lock gate=new();
    CancellationTokenSource? current;
    Task? running;
    string stop="paused";
    bool closed;
    volatile ModelProgress? progress;
    DateTimeOffset retry;
    sealed class ProgressSink(Action<ModelProgress> advance) : IProgress<ModelProgress>
    {
        public void Report(ModelProgress value) => advance(value);
    }

    public Task<IndexWork> InspectAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var job=journal.Inspect();
        return Task.FromResult(new IndexWork(job.State,job.Operation,job.Problem,job.Attempts,job.Sequence,
            new(job.Settings.Automatic,job.Settings.Profile,job.Settings.Captions),progress));
    }

    public Task ControlAsync(string action,IndexWork expected,CancellationToken ct)
    {
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(closed,this);
            ct.ThrowIfCancellationRequested();
            var now=journal.Inspect();
            if(now.Sequence!=expected.Sequence || now.Operation!=expected.Operation || now.State!=expected.State ||
                now.Attempts!=expected.Attempts || now.Settings.Profile!=expected.Settings.Profile ||
                now.Settings.Automatic!=expected.Settings.Automatic || now.Settings.Captions!=expected.Settings.Captions)
                throw new ReadFailure("stale_snapshot");
            return action switch
            {
                "pause" when now.State is "running" or "queued" => PauseAsync(ct),
                "cancel" when now.State is "running" or "queued" or "paused" => CancelAsync(ct),
                "resume" when now.State is "paused" or "cancelled" or "failed" => ResumeAsync(ct),
                "rebuild" when current==null && now.State!="queued" => RebuildAsync(ct),
                "release" when current==null && models is IModelResidency idle => idle.ReleaseIdleAsync(ct),
                _=>throw new ReadFailure("not_available")
            };
        }
    }

    internal Task<ModelStatus> ModelsAsync(CancellationToken ct)=>models.StatusAsync(ct);

    public Task ConfigureAsync(IndexPolicy settings,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(closed,this);
            if(current!=null)throw new ReadFailure("busy");
            journal.Configure(new(settings.Automatic,settings.Profile,settings.Captions));
        }
        return Task.CompletedTask;
    }

    public Task RebuildAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock(gate)
        {
            ObjectDisposedException.ThrowIf(closed,this);
            if (current!=null) throw new ReadFailure("busy");
            if (!ready()) throw new ReadFailure("busy");
            journal.Tick(true);
            retry=DateTimeOffset.MinValue;
        }
        return Task.CompletedTask;
    }
    public Task ResumeAsync(CancellationToken ct) => RebuildAsync(ct);

    // Called by the application host from the same heartbeat that reconciles folder notifications.
    public void Pump()
    {
        lock(gate)
        {
            if (closed || current!=null || DateTimeOffset.UtcNow<retry) return;
            var job=journal.Tick();
            if (job is not {State:"queued",Operation:not null} || !ready())return;
            current=new CancellationTokenSource();
            stop="paused";
            progress=null;
            var token=current.Token;
            running=Task.Run(()=>WorkAsync(job,token));
        }
    }

    async Task WorkAsync(QueuedIndex job,CancellationToken ct)
    {
        bool claimed=false;
        string state="failed";
        string? problem=null;
        try
        {
            var stamp=await library.VersionAsync(ct);
            journal.Start(job.Operation!,stamp);
            claimed=true;
            var observer=new ProgressSink(item=>progress=item);
            await models.BuildAsync(job.Settings.Profile,job.Settings.Captions,observer,ct);
            state="complete";
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { lock(gate) state=stop; }
        catch (ReadFailure e)
        {
            problem=e.Code;
            if (e.Code=="busy")
            {
                state="queued";
                lock(gate) retry=DateTimeOffset.UtcNow.AddSeconds(25);
            }
            else if (e.Code is "stale_snapshot" or "stale_lease") state="idle";
        }
        catch (Exception) { problem="failed"; }
        finally
        {
            lock(gate)
            {
                try { if (claimed) journal.Finish(job.Operation!,state,problem); }
                finally
                {
                    current?.Dispose();
                    current=null;
                    progress=null;
                }
            }
        }
    }

    async Task StopAsync(string state,CancellationToken ct)
    {
        Task? wait;
        lock(gate)
        {
            ct.ThrowIfCancellationRequested();
            if(current==null) { journal.Hold(state); return; }
            stop=state;
            current.Cancel();
            wait=running;
        }
        if(wait!=null) await wait.WaitAsync(ct);
        lock(gate)
        {
            if (current==null && journal.Inspect().State=="queued") journal.Hold(state);
        }
    }

    public Task PauseAsync(CancellationToken ct) => StopAsync("paused",ct);
    public Task CancelAsync(CancellationToken ct) => StopAsync("cancelled",ct);
    public Task AbandonScanAsync(string sourceId,string revision,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        journal.Abandon(sourceId,long.Parse(revision));
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        Task? wait;
        lock(gate)
        {
            closed=true;
            stop="paused";
            current?.Cancel();
            wait=running;
        }
        if (wait!=null) await wait;
    }
}
