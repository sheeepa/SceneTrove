using System.Text.Json;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.UseCases;

namespace SceneTrove.Host;

internal sealed class ReadPeer : IDisposable
{
    readonly ReadServices services;
    readonly Func<bool> begin;
    readonly Action finished;
    readonly CancellationTokenSource lifetime;
    readonly SemaphoreSlim sending = new(1, 1);
    readonly Dictionary<long, (Task Work, CancellationTokenSource Cancel)> active = [];
    readonly Lock gate = new();
    DateTimeOffset expiry;
    Approval? grant;

    sealed record Approval(CatalogStamp Stamp, HashSet<PackKey> Packs, ClientApproval Options, AuthorizedReads Queries);

    public string Code { get; }

    public ReadPeer(string code, ReadServices services, CancellationToken stop, Func<bool> begin, Action finished)
    {
        Code = code;
        this.services = services;
        this.begin = begin;
        this.finished = finished;
        lifetime = CancellationTokenSource.CreateLinkedTokenSource(stop);
        expiry = services.Clock.GetUtcNow().AddMinutes(3);
        lifetime.CancelAfter(TimeSpan.FromMinutes(3));
    }

    public AccessPeer Status
    {
        get
        {
            lock (gate) return new(Code, grant != null, grant?.Packs.Select(p => p.PackId).ToArray() ?? [],
                grant?.Options.Previews==true,expiry,grant?.Options.Organize==true,grant?.Options.CheckExport==true,
                grant?.Options.Client,grant?.Options.Backup==true,grant?.Options.Relationships==true,grant?.Options.Basket==true,grant?.Options.SaveCollection==true,
                grant?.Options.MoveTicket!=null,grant?.Options.Products==true,grant?.Options.SheetTicket!=null,grant?.Options.ProjectTicket!=null && grant.Queries.OriginalAccess==null,
                grant?.Options.DeepReview==true,grant?.Options.ModelJobs==true,grant?.Options.ReferenceImage!=null,grant?.Options.Comparison!=null,grant?.Queries.OriginalAccess,grant?.Options.Review!=null,grant?.Options.Studio?.Grants??StudioGrant.None,grant?.Options.Automatic==true);
        }
    }

    public bool StillValid(CatalogStamp now, CatalogPack[] current)
    {
        lock (gate) return !lifetime.IsCancellationRequested && services.Clock.GetUtcNow() < expiry &&
            (grant == null || grant.Stamp.LibraryId == now.LibraryId && grant.Stamp.InstanceId == now.InstanceId &&
            grant.Stamp.ScopeEpoch == now.ScopeEpoch && grant.Packs.IsSubsetOf(current.Select(p => p.Key)));
    }

    public void Grant(CatalogStamp stamp, HashSet<PackKey> packs, ClientApproval options)
    {
        lock (gate)
        {
            if (lifetime.IsCancellationRequested || grant != null || services.Clock.GetUtcNow() >= expiry)
                throw new ReadFailure("not_available");
            var end=services.Clock.GetUtcNow().AddMinutes(30);
            var queries=services.Authorize(stamp,packs,options,lifetime.Token,end,Code);
            expiry=end;
            lifetime.CancelAfter(TimeSpan.FromMinutes(30));
            grant = new(stamp,packs,options,queries);
        }
    }

    public void Revoke() => lifetime.Cancel();

    public async Task RunAsync(Stream stream)
    {
        using var start = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        start.CancelAfter(TimeSpan.FromSeconds(3));
        if (await ReadWire.ReadAsync(stream, start.Token, true) is not
            { Id: 0, Call.Tool: "hello", Reply: null, Cancel: false }) return;
        var hello = new ReadReply(Data: JsonSerializer.SerializeToElement(new { pair_code = Code }));
        await ReadWire.WriteAsync(stream, new(0, Reply: hello), start.Token);
        long previous = 0;
        try
        {
            while (await ReadWire.ReadAsync(stream, lifetime.Token, true) is { Id: > 0, Reply: null } frame)
            {
                foreach (var id in active.Where(pair => pair.Value.Work.IsCompleted).Select(pair => pair.Key).ToArray())
                {
                    var prior = active[id];
                    active.Remove(id);
                    prior.Cancel.Dispose();
                    await prior.Work;
                }
                if (frame is { Cancel: true, Call: null })
                {
                    if (active.TryGetValue(frame.Id, out var pending)) pending.Cancel.Cancel();
                    continue;
                }
                if (frame.Cancel || frame.Id <= previous || frame.Call == null || active.Count >= 8) break;
                previous = frame.Id;
                var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                cancel.CancelAfter(TimeSpan.FromSeconds(22));
                active.Add(frame.Id, (HandleRequestAsync(stream, frame.Id, frame.Call, cancel.Token), cancel));
            }
        }
        finally
        {
            Revoke();
            try { await Task.WhenAll(active.Values.Select(entry => entry.Work)); }
            finally { foreach (var entry in active.Values) entry.Cancel.Dispose(); }
        }
    }

    async Task HandleRequestAsync(Stream stream,long id,ReadCall call,CancellationToken token)
    {
        if(!begin())return;
        try {await RespondAsync(stream,id,call,token);}
        finally {finished();}
    }

    async Task RespondAsync(Stream stream, long id, ReadCall call, CancellationToken ct)
    {
        Approval? current;
        lock (gate) current = grant;
        ReadReply reply;
        AuthorizedReads.Prepared? prepared = null;
        try
        {
            if (current != null) prepared = await current.Queries.ExecuteAsync(call, ct);
            reply = prepared?.Reply ?? new("not_available");
        }
        catch (ReadFailure failure) { reply = new(failure.Code); }
        catch (CoreError error)
        {
            reply = new(error.Code switch
            {
                "ListExpired" or "RevisionConflict" => "stale_snapshot",
                "ProviderUnavailable" => "model_unavailable",
                "Busy" => "busy", "InvalidInput" => "invalid_input", _ => "not_available"
            });
        }
        catch (OperationCanceledException) { reply = new("timeout"); }
        catch (IOException) { reply = new("library_not_ready"); }
        catch (Exception) { reply = new("failed"); }

        await sending.WaitAsync(lifetime.Token);
        try
        {
            if (prepared != null && current != null)
            {
                try { await current.Queries.CheckBeforeSendAsync(prepared, ct); }
                catch (ReadFailure failure) { reply = new(failure.Code); }
                catch (Exception) { reply = new("not_available"); }
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            if (ct.IsCancellationRequested) reply = new("timeout");
            lock (gate)
            {
                if (services.Clock.GetUtcNow() >= expiry || lifetime.IsCancellationRequested) return;
            }
            await ReadWire.WriteAsync(stream, new(id, Reply: reply), timeout.Token);
        }
        catch { Revoke(); throw; }
        finally { sending.Release(); }
    }

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        sending.Dispose();
    }
}
