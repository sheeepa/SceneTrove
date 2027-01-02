using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Adapters;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Host;

public sealed class AccessManager(ReadServices services, string library) : IClientApproval, IClientWork, IAsyncDisposable
{
    static readonly string Config = JsonSerializer.Serialize(new
    {
        mcpServers = new { scenetrove = new { command = Path.Combine(AppContext.BaseDirectory, "SceneTrove.Mcp.exe"),
            args = Array.Empty<string>() } }
    }, new JsonSerializerOptions { WriteIndented = true });

    readonly Lock gate = new();
    readonly Dictionary<string, ReadPeer> peers = [];
    readonly List<Task> retiring = [];
    LocalReaderPipe? listener;
    bool disposed;
    int executing;
    public int ActiveRequests {get {lock(gate)return executing;}}

    public bool TryDisableIfIdle()
    {
        lock(gate)
        {
            if(executing!=0)return false;
            Disable();
            return true;
        }
    }

    bool StartRequest(string code)
    {
        lock(gate)
        {
            if(disposed || listener==null || !peers.ContainsKey(code))return false;
            executing++;
            return true;
        }
    }

    void EndRequest(){lock(gate)executing--;}

    public void Enable()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (listener is { Alive: true }) return;
            if (listener != null) Disable();
            listener = new LocalReaderPipe(ServeAsync);
        }
    }

    public void Disable()
    {
        lock (gate)
        {
            if (listener == null) return;
            listener.Dispose();
            retiring.RemoveAll(task => task.IsCompletedSuccessfully);
            retiring.Add(listener.DrainAsync());
            listener = null;
            foreach (var peer in peers.Values.ToArray()) peer.Revoke();
            peers.Clear();
        }
    }

    public void Revoke(string pairCode)
    {
        lock (gate)
        {
            if (peers.Remove(pairCode, out var peer)) peer.Revoke();
        }
    }

    async Task ServeAsync(Stream stream, CancellationToken stop)
    {
        ReadPeer peer;
        lock (gate)
        {
            stop.ThrowIfCancellationRequested();
            if (disposed || listener == null || peers.Count >= 8) return;
            string code;
            do { code = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)); } while (peers.ContainsKey(code));
            peer = new(code, services, stop, () => StartRequest(code), EndRequest);
            peers.Add(code, peer);
        }
        try { await peer.RunAsync(stream); }
        finally
        {
            lock (gate)
            {
                if (peers.GetValueOrDefault(peer.Code) == peer) peers.Remove(peer.Code);
                peer.Dispose();
            }
        }
    }

    async Task<(CatalogStamp Stamp, string Token, CatalogPack[] Packs)> CurrentAsync(CancellationToken ct)
    {
        var snapshot = services.Desktop;
        var stamp = await snapshot.StartAsync(ct);
        var packs = await snapshot.PacksAsync(stamp, ct);
        await snapshot.FinishAsync(stamp, ct);
        var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { stamp, packs })));
        return (stamp, token, packs);
    }

    public async Task<AccessStatus> StatusAsync(CancellationToken ct)
    {
        var data = await CurrentAsync(ct);
        var packs = data.Packs.Select(p => new AccessPack(p.Key.PackId, p.Name,
            p.SourceLabel + " · " + p.Key.SourceId + " · " + p.Key.PackId)).ToArray();
        lock (gate)
        {
            foreach (var peer in peers.Values.ToArray())
                if (!peer.StillValid(data.Stamp, data.Packs)) Revoke(peer.Code);
            return new(listener is { Alive: true }, library, Config, data.Token, packs,
                peers.Values.Select(peer => peer.Status).ToArray());
        }
    }

    public Task GrantAsync(string pairCode, string snapshot, string[] packIds, bool previews, CancellationToken ct) =>
        GrantOperationsAsync(pairCode,snapshot,packIds,new(previews,false,false),ct);

    public async Task<ClientIdentity[]> ReceiptOwnersAsync(CancellationToken ct)
    {
        var stamp=await services.Desktop.StartAsync(ct);
        var choices=services.Operations?.Owners(stamp) ?? [];
        await services.Desktop.FinishAsync(stamp,ct);
        return choices;
    }

    public async Task GrantOperationsAsync(string pairCode,string snapshot,string[] packIds,ClientApproval approval,CancellationToken ct)
    {
        if(approval.ReferenceImage is {} reference)
        {
            if(reference.Length is 0 or >8388608 || services.NormalizeReference is not {} normalize)
                throw new ReadFailure("invalid_input");
            var input=reference.ToArray();
            approval=approval with { ReferenceImage=await Task.Run(()=>normalize(input),ct) };
        }
        var client=approval.Client?.Trim().Normalize();
        if (client is {Length:>64} || client?.Any(c=>!char.IsLetterOrDigit(c) && c is not (' ' or '-' or '_' or '.'))==true ||
            (approval.Organize || approval.CheckExport || approval.Relationships) && services.Operations==null)
            throw new ReadFailure("invalid_input");
        if (approval.SaveCollection && !approval.Basket) throw new ReadFailure("invalid_input");
        if(approval.Products && services.Operations?.SupportsProducts!=true)throw new ReadFailure("not_available");
        if (approval.Basket && services.Operations?.Baskets==null) throw new ReadFailure("not_available");
        approval=approval with {Client=string.IsNullOrWhiteSpace(client)?null:client};
        var data = await CurrentAsync(ct);
        if (approval.ResumeClientId is {} id)
        {
            var owner=services.Operations?.Owners(data.Stamp).SingleOrDefault(c=>c.Id==id);
            if (owner==null || !approval.Organize && !approval.Relationships && !approval.Basket && !approval.Products || approval.Client!=null) throw new ReadFailure("not_available");
            approval=approval with {Client=owner.Label};
        }
        var allowed = data.Packs.Where(p => packIds.Contains(p.Key.PackId)).Select(p => p.Key).ToHashSet();
        if(approval.Comparison is {} compare && (compare.Client!=pairCode || compare.Library!=data.Stamp.LibraryId ||
            allowed.Count!=data.Packs.Length))throw new ReadFailure("not_available");
        if(approval.Automatic && approval.Review==null)throw new ReadFailure("not_available");
        if(approval.Studio is {} studio)
            StudioPolicy.Validate(studio.Grants,approval.Previews,allowed.Count==data.Packs.Length);
        if(approval.ModelJobs && (services.ModelJobs==null || allowed.Count!=data.Packs.Length))
            throw new ReadFailure("not_available");
        if (approval.Backup && (services.Backup==null || allowed.Count!=data.Packs.Length))
            throw new ReadFailure("not_available");
        if(approval.ProjectTicket!=null && (services.BindProject==null || approval.SheetTicket!=null ||
           approval.MoveTicket!=null || !Guid.TryParseExact(approval.ProjectTicket,"N",out _)))throw new ReadFailure("not_available");
        if(approval.SheetTicket!=null && (services.BindSheet==null || approval.MoveTicket!=null ||
            !Guid.TryParseExact(approval.SheetTicket,"N",out _)))throw new ReadFailure("not_available");
        if(approval.MoveTicket!=null && (services.BindMove==null || allowed.Count!=data.Packs.Length ||
            !Guid.TryParseExact(approval.MoveTicket,"N",out _)))throw new ReadFailure("not_available");
        if (snapshot != data.Token || packIds.Length is < 1 or > 128 || allowed.Count != packIds.Length)
            throw new ReadFailure("stale_snapshot");
        lock (gate)
        {
            ct.ThrowIfCancellationRequested();
            if (listener is not { Alive: true } || !peers.TryGetValue(pairCode, out var peer))
                throw new ReadFailure("not_available");
            peer.Grant(data.Stamp, allowed, approval);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task[] pending;
        lock (gate)
        {
            disposed = true;
            Disable();
            pending = [.. retiring];
        }
        await Task.WhenAll(pending).ConfigureAwait(false);
    }
}
