using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
namespace SceneTrove.Adapters.Models;

public sealed partial class ManagedSearch
{
    string operation = "";
    string? failure;
    int config = 1;
    CancellationTokenSource? build;
    Task? completion;
    bool paused;
    string phase = "idle";

    static int Recipe(ModelIndexInfo index) =>
        1 | (index.Captions ? 16 : 0) | (index.ProfileId == "gem.cuda" ? 32 : 0);

    public Task<SearchState> ReadSearchAsync(CancellationToken ct) => Translate(async () =>
    {
        var status = await center.StatusAsync(ct);
        var active = status.Active is { Current:true } ? status.Active : null;
        var previous = status.Previous is { Current:true } ? status.Previous : null;
        bool Enabled(string role) => status.Components.Any(c => c.Role == role && c.Enabled);
        lock (gate)
        {
            bool running = build != null || status.Running;
            var pending = status.Pending;
            var saved = pending is { ProfileId:"gem" or "gem.cuda", Eligible: > 0 } ?
                new SearchCheckpoint(Recipe(pending), null, pending.Documents + pending.Pictures, 0) : null;
            string progress = !Enabled("Search") ? "disabled" : running ? build != null ? phase : "checking" :
                failure != null ? "failed" : paused || saved != null ? "paused" : active != null ? "ready" :
                status.Active == null ? "idle" : "stale";
            // The old status counts individual vectors, the new work queue reports assets.
            // Keep those counters separate. Coverage is the published count, not the pending draft.
            return new SearchState(progress, running, operation,
                build != null ? config : pending != null ? Recipe(pending) : active != null ? Recipe(active) : 1,
                active == null ? null : Recipe(active), status.ActiveRevision, previous == null ? null : Recipe(previous), failure,
                active?.Eligible ?? 0, active?.Pictures ?? 0, Total:0, Done:0, Inferred:0, Reused:0, Encoded:0,
                Hits:0, Captioned:0, Generated:0, Failures:0, CheckedFiles:0, Eligible:pending?.Eligible ?? active?.Eligible ?? 0,
                Saved:saved, Acceleration:Enabled("Accelerator"), CanCaption:Enabled("Caption"),
                Covered:active?.Documents ?? 0, CoveredImages:active?.Pictures ?? 0);
        }
    });

    public Task<SearchState> ChangeSearchAsync(string command, int? choice, string? source, string id,
        CancellationToken ct) => Translate(async () =>
    {
        ct.ThrowIfCancellationRequested();
        if (source != null || string.IsNullOrWhiteSpace(id)) throw Error("CapabilityDenied");
        lock (gate)
        {
            if (closed) throw Error("ListExpired");
            if (operation == id || build != null) throw Error("Busy");
            if (command == "build")
            {
                if (choice is not (1 or 17 or 33 or 49)) throw Error("CapabilityDenied");
                config = choice.Value;
                phase = "starting";
                operation = id;
                paused = false;
                failure = null;
                build = new();
                completion = BuildTask(config, build);
            }
            else if (command is not ("rollback" or "disable")) throw Error("CapabilityDenied");
        }
        if (command == "rollback") await center.RollbackAsync(ct);
        if (command == "disable") await center.EnableAsync("Search", false, null, ct);
        if (command != "build")
            lock (gate)
            {
                operation = id;
                failure = null;
                paused = false;
            }
        return await ReadSearchAsync(ct);
    });

    sealed class BuildProgress(Action<ModelProgress> notify) : IProgress<ModelProgress>
    {
        public void Report(ModelProgress value) => notify(value);
    }

    async Task BuildTask(int selected, CancellationTokenSource source)
    {
        try
        {
            var progress = new BuildProgress(p =>
            {
                lock (gate)
                    if (!source.IsCancellationRequested)
                        phase = p.Step == "verify" ? "checking" : p.Done == p.Total ? "activating" : "documents";
            });
            await center.BuildAsync((selected & 32) == 0 ? "gem" : "gem.cuda", (selected & 16) != 0,
                progress, source.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { lock (gate) paused = true; }
        catch (ReadFailure e) { lock (gate) failure = Code(e.Code); }
        catch (Exception) { lock (gate) failure = "ProviderUnavailable"; }
        finally
        {
            lock (gate) { build = null; source.Dispose(); }
        }
    }

    public async Task<SearchState> PauseIndexAsync(string expectedOperation, string id, CancellationToken ct)
    {
        Task wait;
        lock (gate)
        {
            if (closed || build == null || completion == null || operation != expectedOperation || phase == "activating")
                throw Error("ListExpired");
            phase = "pausing";
            build.Cancel();
            wait = completion;
        }
        await wait.WaitAsync(ct).ConfigureAwait(false);
        return await ReadSearchAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        Task? wait;
        lock (gate)
        {
            closed = true;
            build?.Cancel();
            wait = completion;
            foreach (string key in references.Keys) Pictures.Release(key);
            references.Clear();
            pages.Clear();
        }
        if (wait != null) await wait.ConfigureAwait(false);
    }
}
