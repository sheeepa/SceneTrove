using System.Globalization;
using System.Text.Json;
using SceneTrove.Kernel;
using SceneTrove.Modules.Models.Contracts;
namespace SceneTrove.Adapters.Models;

public sealed partial class LocalModelKit
{
    const string Previous = "semantic-v1/encode-1";
    const string Api = "semantic-v1/encode-2";
    sealed record Reply(string Api, string Seq, string Key, bool Vision, string Role, string Device, double Ms, float[][] Values);
    sealed record Fields(string Object, string Part, string Colors, string Materials, string Wear, string Structure, string Style);
    sealed record Description(string Api, string Device, string Image, Fields Fields);

    PinnedModel? search;
    PinnedModel? caption;
    PinnedModel? custom;
    PinnedModel? accelerator;
    string? current;
    readonly Dictionary<string,ModelWorker> workers = new(StringComparer.Ordinal);
    long sequence;
    int waiting;
    Timer? release;
    long lastAccess;
    static readonly TimeSpan Idle = TimeSpan.FromMinutes(3);

    async Task<T> Exclusive<T>(Func<Task<T>> action, CancellationToken ct)
    {
        if (Interlocked.Increment(ref waiting) > 9)
        {
            Interlocked.Decrement(ref waiting);
            throw new ReadFailure("busy");
        }
        try
        {
            await execution.WaitAsync(ct);
            try
            {
                CheckWindows();
                CheckHome();
                return await action();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (ReadFailure) { throw; }
            catch (Exception)
            {
                ResetWorkers();
                throw new ReadFailure("model_unavailable");
            }
            finally
            {
                if (!disposed) ScheduleRelease();
                execution.Release();
            }
        }
        finally { Interlocked.Decrement(ref waiting); }
    }

    void ScheduleRelease()
    {
        lastAccess=Environment.TickCount64;
        release??=new Timer(ReleaseIdle,null,Idle,TimeSpan.FromSeconds(45));
    }

    void ReleaseIdle(object? state)
    {
        if (!execution.Wait(0)) return;
        try
        {
            if (!disposed && Environment.TickCount64 - lastAccess >= Idle.TotalMilliseconds) ResetWorkers();
        }
        finally { execution.Release(); }
    }

    void Prepare(ModelSpace profile, bool captions, bool background, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var grant = ReadConsent();
        bool gpu = profile.Id == "gem.cuda" && background;
        if(managedLibrary && (captions || gpu))throw new ReadFailure("incompatible_model");
        if (!grant.Search || captions && !grant.Caption || gpu && !grant.Accelerator)
            throw new ReadFailure("not_available");
        ModelJob.CheckEditor(background?null:foreground);
        ModelFiles.Space(cacheRoot??home, 32L << 20);
        if (current != null && current != profile.Id) ResetWorkers();
        string path = Location("Search");
        if (search != null && search.Root != path) ResetWorkers();
        if (search == null)
        {
            ModelJob.CheckEditor(background?null:foreground,start:true);
            search = PinnedModel.Component("Search", path, ct);
        }
        bool Accepts(ModelSpace selected) => (background ? selected : selected.Reader(profile.Signature)) == profile;
        if (profile.Id is not ("gem" or "gem.cuda"))
        {
            if (profile.Id.Length != 64 || !profile.Id.All(Uri.IsHexDigit)) throw new ReadFailure("incompatible_model");
            var dest = Path.Combine(Weights,profile.Id);
            var data = CustomWeights.Read(Path.Combine(dest, "model.stmodel"));
            if (!Accepts(ModelPackages.Profile(data))) throw new ReadFailure("incompatible_model");
            if (data.Sha256 != ModelPackages.Weights) custom ??= PinnedModel.Custom(dest, path, data, ct);
        }
        else if (!Accepts(ModelPackages.Profile(gpu: profile.Id == "gem.cuda")))
            throw new ReadFailure("incompatible_model");
        if(profile.Id=="gem" && managedLibrary && grant.WeightsFolder is {} selected)
        {
            if(custom!=null && custom.Root!=selected)throw new ReadFailure("stale_snapshot");
            custom??=PinnedModel.Native(selected,path,ct);
        }
        current = profile.Id;
        if (captions && caption == null && background)
            caption = PinnedModel.Component("Caption", Location("Caption"), ct);
        if (gpu && accelerator == null)
            accelerator = PinnedModel.Component("Accelerator", Location("Accelerator"), ct);
    }

    public Task PrepareAsync(ModelSpace profile, bool captions, bool background, CancellationToken ct) =>
        Exclusive(() => { Prepare(profile, captions, background, ct); return Task.FromResult(true); }, ct);

    async Task<T> Call<T>(string kind, byte[] script, byte[] header, byte[][] images, bool background, int seconds,
        CancellationToken ct) where T : class
    {
        try
        {
            if (!workers.TryGetValue(kind, out var worker))
            {
                var runtime = search ?? throw new ReadFailure("model_unavailable");
                var assets = kind == "caption" ? caption ?? throw new ReadFailure("model_unavailable") : custom ?? runtime;
                runtime.Check(ct);
                if (assets != runtime) assets.Check(ct);
                var extension = kind == "cuda" ? accelerator ?? throw new ReadFailure("model_unavailable") : null;
                extension?.Check(ct);
                var area=cacheRoot==null?ModelFiles.Folder(home,"ModelsV1"):ModelFiles.Folder(cacheRoot,libraryId);
                var temp=ModelFiles.Folder(area,"Inference");
                worker = new(runtime.Root, assets.Root, temp, script, extension?.Root,background?null:foreground);
                workers.Add(kind, worker);
            }
            var response = await worker.CallAsync(header, images, background, TimeSpan.FromSeconds(seconds), ct,
                background?null:foreground);
            return JsonSerializer.Deserialize<T>(response, ModelPackages.Json) ?? throw new ReadFailure("model_unavailable");
        }
        catch
        {
            if (workers.Remove(kind, out var stale)) stale.Dispose();
            throw;
        }
    }

    public Task<float[][]> EncodeAsync(ModelSpace profile, EncodingRole task, string[] texts, byte[][] images,
        bool background, CancellationToken ct, string?[]? titles = null) => Exclusive(async () =>
    {
        bool vision = task is EncodingRole.Combined or EncodingRole.Pictures;
        bool gpu = background && profile.Id == "gem.cuda" && task is EncodingRole.Documents or EncodingRole.Pictures;
        if(!background && (task==EncodingRole.Documents || texts.Length>1 || images.Length>1))
            ModelJob.CheckEditor();
        Prepare(profile, false, background, ct);
        // The same Gemma encoder accepts both text and image prompts. Keep the smaller
        // text-only load on text-first runs. A resident vision worker can serve both.
        if(!gpu)
        {
            vision|=workers.ContainsKey("vision");
            if(vision && workers.Remove("text",out var text))text.Dispose();
        }
        string seq = (++sequence).ToString(CultureInfo.InvariantCulture);
        string role = task.ToString().ToLowerInvariant();
        string api = profile.Prior || profile.Id == "gem.cuda" ? Previous : Api;
        var sizes = images.Select(p => p.Length).ToArray();
        var frame = api == Previous
            ? JsonSerializer.SerializeToUtf8Bytes(new { api, seq, key = "gem", vision, role, texts, sizes })
            : JsonSerializer.SerializeToUtf8Bytes(new { api, seq, key = "gem", vision, role, texts, sizes, titles });
        string lane = gpu ? "cuda" : vision ? "vision" : "text";
        var response = await Call<Reply>(lane, gpu ? ModelPackages.Gpu : ModelPackages.Encoder, frame,
            images, background, vision || gpu ? 180 : 60, ct);
        if (response.Api != api || response.Seq != seq || response.Key != "gem" || response.Vision != vision ||
            response.Role != role || response.Device != (gpu ? "cuda-fp32" : "cpu") ||
            !double.IsFinite(response.Ms) || response.Ms < 0) throw new ReadFailure("model_unavailable");
        return response.Values;
    }, ct);

    public Task<Analysis> DescribeAsync(ModelSpace profile, byte[] png, CancellationToken ct) => Exclusive(async () =>
    {
        Prepare(profile, true, true, ct);
        var image = ModelFiles.Hash(png);
        var frame = JsonSerializer.SerializeToUtf8Bytes(new { api = "caption-1", image, size = png.Length });
        var result = await Call<Description>("caption", ModelPackages.Caption, frame, [png], true, 150, ct);
        if (result.Api != "caption-1" || result.Device != "cpu" || result.Image != image)
            throw new ReadFailure("model_unavailable");
        var fields = result.Fields;
        return new Analysis(fields.Object, fields.Part, fields.Colors, fields.Materials, fields.Wear,
            fields.Structure, fields.Style);
    }, ct);

    void ResetWorkers()
    {
        foreach (var worker in workers.Values) worker.Dispose();
        workers.Clear();
        search?.Dispose(); search = null;
        custom?.Dispose(); custom = null;
        caption?.Dispose(); caption = null;
        accelerator?.Dispose(); accelerator = null;
        current = null;
    }

    public void Unload()
    {
        execution.Wait();
        try { ResetWorkers(); }
        finally { execution.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await execution.WaitAsync();
        try
        {
            disposed = true;
            foreground=null;
            release?.Dispose();
            ResetWorkers();
        }
        finally { execution.Release(); }
    }
}
