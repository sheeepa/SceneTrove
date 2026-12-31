using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Models.Contracts;
using SceneTrove.Modules.Preview.Contracts;
using SceneTrove.Modules.Search.Contracts;
namespace SceneTrove.UseCases;

public sealed partial class ModelCenter(IModelService models, IVectorSearch vectors, ILibraryVersion library,
    ICatalogReader catalog, ISearchReader names, IThumbnailSource thumbnails,
    Func<AssetReference,CancellationToken,Task<string?>>? confirmedName = null,
    Func<AssetReference,CancellationToken,Task<ViewInput[]>>? extraViews = null,
    Func<CatalogStamp,AssetReference,CancellationToken,string?>? confirmedTerms = null) : IModelCenter, ISearchReader, IModelReferences, IModelResidency
{
    readonly SemaphoreSlim writer = new(1, 1);
    readonly CancellationTokenSource lifetime = new();
    readonly object lifecycle = new();
    readonly TaskCompletionSource idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
    CancellationTokenSource readers = new();
    int calls;
    bool closing;
    bool revoking;

    Task<T> Run<T>(Func<CancellationToken,Task<T>> action, CancellationToken token, bool write = false,
        bool revoke = false)
    {
        CancellationTokenSource linked;
        lock (lifecycle)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            token.ThrowIfCancellationRequested();
            if (revoking) throw new ReadFailure("busy");
            if (revoke)
            {
                revoking = true;
                readers.Cancel();
                readers.Dispose();
                readers = new();
            }
            linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, readers.Token);
            calls++;
        }
        return Task.Run(async () =>
        {
            bool acquired = false;
            try
            {
                var ct = linked.Token;
                ct.ThrowIfCancellationRequested();
                if (write)
                {
                    acquired = await writer.WaitAsync(revoke ? Timeout.Infinite : 0, ct);
                    if (!acquired) throw new ReadFailure("busy");
                }
                var result = await action(ct);
                if (!write) ct.ThrowIfCancellationRequested();
                return result;
            }
            catch (ReadFailure) { throw; }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { throw; }
            catch (Exception) { throw new ReadFailure("model_unavailable"); }
            finally
            {
                if (acquired) writer.Release();
                linked.Dispose();
                lock (lifecycle)
                {
                    if (revoke) revoking = false;
                    if (--calls == 0 && closing) idle.TrySetResult();
                }
            }
        });
    }

    public async ValueTask DisposeAsync()
    {
        lock (lifecycle)
        {
            if (closing) return;
            closing = true;
            lifetime.Cancel();
            if (calls == 0) idle.TrySetResult();
        }
        await idle.Task.ConfigureAwait(false);
        lock (pictures) pictures.Clear();
        lock (cursors) cursors.Clear();
        await models.DisposeAsync().ConfigureAwait(false);
        vectors.Dispose();
        readers.Dispose();
        writer.Dispose();
        lifetime.Dispose();
    }

    public Task ReleaseIdleAsync(CancellationToken ct)=>Run(async token=>
    {
        var stamp=await SessionAsync(token);
        lock(lifecycle)
        {
            if(closing || calls!=1)throw new ReadFailure("busy");
            token.ThrowIfCancellationRequested();
            models.Unload();
        }
        await Recheck(stamp,token);
        return true;
    },ct,write:true);

    public Task<ModelStatus> StatusAsync(CancellationToken ct) => Run(async token =>
    {
        var stamp = await SessionAsync(token);
        var inventory = models.Inventory();
        var state = vectors.Inspect();
        ModelIndexInfo? Info(VectorGeneration? g) => g == null ? null : g.Scope != VectorScope.From(stamp)
            ? new(g.Id, g.ProfileId, g.CaptionSpace != null, 0, 0, 0, false)
            : new(g.Id, g.ProfileId, g.CaptionSpace != null, g.Documents, g.Pictures, g.Eligible, vectors.Available(g, stamp),
                inventory.Profiles.Any(p => p.Id == g.ProfileId && p.PriorSignature == g.Space));
        await Recheck(stamp, token);
        var active = Info(state.Active);
        return new ModelStatus(inventory.Components.Select(c => new ModelComponent(c.Role, c.State, c.Enabled, c.Bytes)).ToArray(),
            inventory.Profiles.Select(p => new ModelProfile(p.Id, p.Name, p.Revision, p.Source, p.License)).ToArray(),
            active, Info(state.Previous), Info(state.Pending), writer.CurrentCount == 0,
            active?.Current == true ? state.Epoch + "." + inventory.Revision : null);
    }, ct);

    public Task<ModelImport> InspectAsync(string path, CancellationToken ct) => Run(async token =>
    {
        await SessionAsync(token);
        var offer = await models.InspectAsync(path, token);
        return new ModelImport(offer.Ticket, offer.Role, offer.Name, offer.Revision, offer.Source, offer.License, offer.Bytes);
    }, ct);

    static Action<string,long,long> Progress(IProgress<ModelProgress>? sink) =>
        (step, done, total) => sink?.Report(new(step, done, total));

    public Task ImportAsync(string ticket, IProgress<ModelProgress>? progress, CancellationToken ct) => Run(async token =>
    {
        await SessionAsync(token);
        await models.InstallAsync(ticket, Progress(progress), token);
        return true;
    }, ct, write: true);

    public Task EnableAsync(string role, bool enabled, IProgress<ModelProgress>? progress, CancellationToken ct) =>
        Run(async token =>
        {
            await SessionAsync(token);
            await models.SetEnabledAsync(role, enabled, Progress(progress), token);
            return true;
        }, ct, write: true, revoke: !enabled);

    async Task<CatalogStamp> SessionAsync(CancellationToken ct)
    {
        var stamp = await library.VersionAsync(ct);
        if (stamp.LibraryId != models.LibraryId) throw new ReadFailure("not_available");
        return stamp;
    }

    async Task Recheck(CatalogStamp expected, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (await SessionAsync(ct) != expected) throw new ReadFailure("stale_snapshot");
        ct.ThrowIfCancellationRequested();
    }

    public Task BuildAsync(string profileId, bool captions, IProgress<ModelProgress>? progress, CancellationToken ct) =>
        Run(async token =>
        {
            var stamp = await SessionAsync(token);
            var profile = models.Resolve(profileId, captions);
            var items = await CollectAsync(stamp, null, null, token);
            async Task<VectorInput> Source(CatalogItem item, CancellationToken cancellation)
            {
                var facts = await catalog.FactsAsync(item, cancellation);
                var verified = confirmedName == null ? null :
                    await confirmedName(new(stamp.LibraryId, item.AssetId, item.Revision), cancellation);
                var image = await thumbnails.ThumbnailAsync(item, cancellation);
                await Recheck(stamp, cancellation);
                var views = item.Kind != "model" || extraViews == null ? null :
                    await extraViews(new(stamp.LibraryId, item.AssetId, item.Revision), cancellation);
                await Recheck(stamp, cancellation);
                var terms = confirmedTerms?.Invoke(stamp, new(stamp.LibraryId, item.AssetId, item.Revision), cancellation);
                return new(item, facts, image, verified, views, terms);
            }
            await vectors.BuildAsync(stamp, profile, captions, items, Source, t => Recheck(stamp, t),
                Progress(progress), token);
            await Recheck(stamp, token);
            return true;
        }, ct, write: true);

    public Task RollbackAsync(CancellationToken ct) => Run(async token =>
    {
        var stamp = await SessionAsync(token);
        await vectors.RollbackAsync(stamp, t => Recheck(stamp, t), token);
        await Recheck(stamp, token);
        return true;
    }, ct, write: true);

    public Task<ModelSuggestion?> SuggestAsync(AssetReference asset, CancellationToken ct) =>
        Run<ModelSuggestion?>(async token =>
        {
            var stamp = await SessionAsync(token);
            var item = await CurrentAsset(asset, stamp, token);
            var png = await thumbnails.ThumbnailAsync(item, token);
            await Recheck(stamp, token);
            if (png.Length == 0) return null;
            var version = models.Inventory().Revision;
            var result = await vectors.DescribeAsync(png, token);
            if (version != models.Inventory().Revision) throw new ReadFailure("stale_snapshot");
            await Recheck(stamp, token);
            return new(asset, "Qwen3-VL 2B · Q4_K_M", result.Subject, result.Part, result.Colors,
                result.Materials, result.Wear, result.Structure, result.Style);
        }, ct);
}
