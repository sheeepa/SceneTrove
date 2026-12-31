using System.Text;
using System.Text.Json;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Models.Contracts;
namespace SceneTrove.Adapters.Models;

public sealed partial class LocalModelKit(string home, string libraryId, IComponents components,
    bool managedLibrary = false,string? modelRoot=null,string? cacheRoot=null) : IModelRuntime
{
    public string LibraryId => libraryId;
    sealed record Consent(string Owner, string Protocol, string Revision, bool Search, bool Caption, bool Accelerator,
        string? SearchFolder=null, string? CaptionFolder=null, string? AcceleratorFolder=null,string? WeightsFolder=null)
    {
        public string? External(string role) => role switch
        {
            "Search"=>SearchFolder,"Caption"=>CaptionFolder,"Accelerator"=>AcceleratorFolder,_=>null
        };
    }
    sealed record Offer(string Path, ImportOffer Details, CustomWeights? Custom, string Before, DateTimeOffset Until, bool Reuse=false);
    sealed class Updates(Action<string,long,long> callback) : IProgress<ComponentProgress>
    {
        string? previous;
        long last;
        public void Report(ComponentProgress step)
        {
            long now = Environment.TickCount64;
            if (step.Phase == previous && step.Done != step.Total && now - last < 100) return;
            previous = step.Phase;
            last = now;
            callback(step.Phase, step.Done, step.Total);
        }
    }

    const string Protocol = "components-v1";
    readonly string folder = Path.Combine(ModelFiles.Check(home), "ModelsV1");
    readonly object sync = new();
    readonly Dictionary<string,Offer> offers = new(StringComparer.Ordinal);
    (string Evidence, LocalPack[] Packs)? cachedPacks;
    readonly SemaphoreSlim execution = new(1, 1);
    bool disposed;
    string ComponentHome=>modelRoot==null?home:Path.Combine(modelRoot,libraryId);
    string Weights=>modelRoot==null?Path.Combine(folder,"Weights"):Path.Combine(ComponentHome,"Weights");
    string PrepareComponents()=>modelRoot==null?home:ModelFiles.Folder(modelRoot,libraryId);
    string Grants => Path.Combine(folder, "approval.json");

    void CheckHome()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        const string managed = "SceneTrove.Managed1";
        const string legacy = "NativeLibrary.id";
        if (!Guid.TryParseExact(libraryId, "N", out var expected) || libraryId != expected.ToString("N") ||
            Path.Exists(Path.Combine(home, managedLibrary ? legacy : managed)) ||
            Encoding.ASCII.GetString(ModelFiles.Read(Path.Combine(home, managedLibrary ? managed : legacy), 32)) != libraryId)
            throw new ReadFailure("not_available");
    }

    Consent ReadConsent()
    {
        CheckHome();
        if (!File.Exists(Grants)) return new(libraryId, Protocol, "none", false, false, false);
        var consent = JsonSerializer.Deserialize<Consent>(ModelFiles.Read(Grants, 16384), ModelPackages.Json);
        if (consent == null || consent.Owner != libraryId || consent.Protocol != Protocol ||
            !Guid.TryParseExact(consent.Revision, "N", out _) || !consent.Search && (consent.Caption || consent.Accelerator || consent.WeightsFolder!=null))
            throw new ReadFailure("invalid_model");
        return consent;
    }

    void WriteConsent(string role, bool enabled, string prior, string? external=null)
    {
        lock (sync)
        {
            var before = ReadConsent();
            if (before.Revision != prior) throw new ReadFailure("stale_snapshot");
            var after = role switch
            {
                "Search" => before with { Search = enabled, Caption = enabled && before.Caption,
                    Accelerator = enabled && before.Accelerator },
                "Weights" when before.Search && enabled && external!=null => before,
                "Caption" when before.Search || !enabled => before with { Caption = enabled },
                "Accelerator" when before.Search || !enabled => before with { Accelerator = enabled },
                _ => throw new ReadFailure("model_unavailable")
            };
            after = after with
            {
                Revision = Guid.NewGuid().ToString("N"),
                SearchFolder = role=="Search" ? external : before.SearchFolder,
                WeightsFolder=role=="Weights"?external:role=="Search"?null:before.WeightsFolder,
                CaptionFolder = role=="Caption" ? external : !after.Caption ? null : before.CaptionFolder,
                AcceleratorFolder = role=="Accelerator" ? external : !after.Accelerator ? null : before.AcceleratorFolder
            };
            ModelFiles.Folder(home, "ModelsV1");
            var next = Path.Combine(folder, after.Revision + ".pending");
            byte[] encoded=JsonSerializer.SerializeToUtf8Bytes(after, ModelPackages.Json);
            if (encoded.Length>16384) throw new ReadFailure("invalid_model_path");
            ModelFiles.New(next, encoded);
            if (ReadConsent() != before) throw new ReadFailure("stale_snapshot");
            File.Move(next, Grants, prior != "none");
        }
    }

    public ModelInventory Inventory()
    {
        lock (sync)
        {
            var selection = ReadConsent();
            var packs = ComponentSnapshot().Select(item =>
            {
                if (selection.External(item.Role) is not {} folder) return item;
                bool valid=false;
                try { valid=Registered(folder).Role==item.Role; }
                catch (Exception e) when (e is ReadFailure or IOException or UnauthorizedAccessException) { }
                return item with { Status=valid ? PackStatus.Registered : PackStatus.Damaged };
            }).ToArray();
            bool search = selection.Search && packs.Any(p => p.Role == "Search" && p.Status == PackStatus.Registered);
            var roles = packs.Select(p => managedLibrary && p.Role is "Caption" or "Accelerator"
                ? new ComponentState(p.Role,"Unverified",false,p.Bytes)
                : new ComponentState(p.Role, p.Status.ToString(), search &&
                p.Status == PackStatus.Registered && p.Role switch
                {
                    "Search" => true, "Caption" => selection.Caption, "Accelerator" => selection.Accelerator, _ => false
                }, p.Bytes)).ToArray();
            var profiles = new List<ModelSpace>();
            if (search)
            {
                profiles.Add(ModelPackages.Profile());
                if (roles.Any(role => role.Role == "Accelerator" && role.Enabled))
                    profiles.Add(ModelPackages.Profile(gpu: true));
                var customRoot = Weights;
                if (Directory.Exists(customRoot))
                {
                    foreach (var dir in Directory.EnumerateDirectories(ModelFiles.Check(customRoot)))
                    {
                        var id = Path.GetFileName(dir);
                        if (id.Length != 64 || !id.All(Uri.IsHexDigit)) continue;
                        var custom = CustomWeights.Read(Path.Combine(dir, "model.stmodel"));
                        if (custom.Id() != id) throw new ReadFailure("invalid_model");
                        profiles.Add(ModelPackages.Profile(custom));
                    }
                }
            }
            return new(roles, profiles.OrderByDescending(p => p.Id == "gem").ThenBy(p => p.Id, StringComparer.Ordinal).ToArray(),
                selection.Revision);
        }
    }

    // ComponentStore authenticates the complete member map. Reuse its parse only while
    // the selected slots AND their manifest bytes match, never as worker admission.
    LocalPack[] ComponentSnapshot()
    {
        string evidence;
        try
        {
            var selected = new StringBuilder();
            foreach (var bundle in ModelPackages.Bundles)
            {
                var path = Path.Combine(ComponentHome, "Components", bundle.Role + ".current");
                if (!File.Exists(path)) { selected.Append('-'); continue; }
                var marker = Encoding.ASCII.GetString(ModelFiles.Read(path, 36));
                var fields = marker.Split(':');
                if (fields is not ["on" or "off", var id] || !Guid.TryParseExact(id, "N", out _))
                    return components.ListPacks();
                using var input = ModelFiles.Open(Path.Combine(ComponentHome, "Components", bundle.Role + "-" + id, "SHA256SUMS.txt"));
                if (input.Length is < 1 or > 8 * 1024 * 1024) return components.ListPacks();
                var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(input));
                if (digest != bundle.Seal) return components.ListPacks();
                selected.Append(bundle.Role).Append(marker).Append(digest);
            }
            evidence = selected.ToString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ReadFailure)
        {
            return components.ListPacks();
        }
        if (cachedPacks is { } prior && prior.Evidence == evidence) return prior.Packs;
        var state = components.ListPacks();
        cachedPacks = (evidence, state);
        return state;
    }

    // A registered directory is only a read-only source. Runtime admission still holds and
    // checks every member, even when the manifest and the active slot look correct.
    static ModelPackages.Spec Registered(string path)
    {
        ModelFiles.Check(path);
        var name=Path.GetFileName(path);
        var pair=name.Split('-');
        if (pair.Length!=2 || !Guid.TryParseExact(pair[1],"N",out var id) || pair[1]!=id.ToString("N") ||
            Path.GetDirectoryName(path) is not {} parent || Path.GetFileName(parent)!="Components")
            throw new ReadFailure("invalid_model_path");
        var bundle=ModelPackages.ByRole(pair[0]);
        if (Encoding.ASCII.GetString(ModelFiles.Read(Path.Combine(parent,bundle.Role+".current"),36))!="on:"+pair[1] ||
            ModelFiles.Hash(ModelFiles.Read(Path.Combine(path,"SHA256SUMS.txt"),8<<20))!=bundle.Seal)
            throw new ReadFailure("invalid_model");
        return bundle;
    }

    public Task<ImportOffer> InspectAsync(string file, CancellationToken ct)
    {
        try { return Task.FromResult(Inspect(file, ct)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or
            ArgumentException or InvalidOperationException or FormatException or OverflowException or InvalidDataException or
            KeyNotFoundException or IndexOutOfRangeException)
        {
            throw new ReadFailure("invalid_model");
        }
    }

    ImportOffer Inspect(string file, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var before = ReadConsent();
        CheckWindows();
        string ticket = Guid.NewGuid().ToString("N");
        ImportOffer details;
        CustomWeights? custom = null;
        bool reuse=Directory.Exists(file);
        bool native=reuse && File.Exists(Path.Combine(ModelFiles.Check(file),"config.json"));
        switch (native?"native":reuse ? "registered" : Path.GetExtension(file).ToLowerInvariant())
        {
            case "native":
                if(!managedLibrary || !before.Search)throw new ReadFailure("model_unavailable");
                using(PinnedModel.Native(file,Location("Search"),ct))
                    details=new(ticket,"Weights","EmbeddingGemma 2 · Safetensors",ModelPackages.Revision,
                        "google/embeddinggemma-2",ModelPackages.WeightLicense,0);
                break;
            case "registered":
            case ".stpack":
                var (spec, size) = reuse ? (Registered(file), 0L) : ModelPackages.Identify(file);
                if(managedLibrary && spec.Role!="Search")throw new ReadFailure("incompatible_model");
                details = spec.Role switch
                {
                    "Search" => new(ticket, spec.Role, "EmbeddingGemma 2", ModelPackages.Revision,
                        "google/embeddinggemma-2", ModelPackages.WeightLicense, size),
                    _ => throw new ReadFailure("invalid_model")
                };
                break;
            case ".stmodel":
                custom = CustomWeights.Read(file);
                using (var weights = ModelFiles.Open(custom.FileName(file, custom.ReuseInstalled ? Location("Search") : "")))
                {
                    CustomWeights.ValidateLayout(weights);
                    details = new(ticket, "Weights", custom.Name, custom.Revision, custom.Source, custom.License, weights.Length);
                }
                break;
            default: throw new ReadFailure("incompatible_model");
        }
        lock (sync)
        {
            while (offers.Count >= 8) offers.Remove(offers.First().Key);
            offers.Add(ticket, new(file, details, custom, before.Revision, DateTimeOffset.UtcNow.AddMinutes(10),reuse));
        }
        return details;
    }

    public async Task InstallAsync(string ticket, Action<string,long,long> report, CancellationToken ct)
    {
        Offer offer;
        lock (sync)
        {
            if (!offers.Remove(ticket, out var item) || item.Until <= DateTimeOffset.UtcNow ||
                ReadConsent().Revision != item.Before) throw new ReadFailure("stale_snapshot");
            offer = item;
        }
        await execution.WaitAsync(ct);
        try
        {
            CheckWindows();
            ct.ThrowIfCancellationRequested();
            if (ReadConsent().Revision != offer.Before) throw new ReadFailure("stale_snapshot");
            string role = offer.Details.Role;
            var inventory = Inventory();
            if (role != "Search" && !inventory.Components.Any(c => c.Enabled && c.Role == "Search"))
                throw new ReadFailure("model_unavailable");
            if (offer.Custom != null)
            {
                var dest=modelRoot==null?ModelFiles.Folder(home,"ModelsV1"):PrepareComponents();
                offer.Custom.Install(offer.Path, ModelFiles.Folder(dest, "Weights"),
                    Location("Search"), report, ct);
                return;
            }
            if(role=="Weights" && offer.Reuse && managedLibrary)
            {
                using var input=PinnedModel.Native(offer.Path,Location("Search"),ct);
                ct.ThrowIfCancellationRequested();
                foreground=null;
                ResetWorkers();
                WriteConsent("Weights",true,offer.Before,offer.Path);
                return;
            }
            if(managedLibrary && role!="Search")throw new ReadFailure("incompatible_model");
            var spec = ModelPackages.ByRole(role);
            if (offer.Reuse)
            {
                if (Registered(offer.Path)!=spec) throw new ReadFailure("invalid_model");
                foreground=null;
                ResetWorkers();
                PinnedModel? proof=PinnedModel.Component(role,offer.Path,ct);
                try
                {
                    ct.ThrowIfCancellationRequested();
                    if(Registered(offer.Path)!=spec)throw new ReadFailure("invalid_model");
                    WriteConsent(role,true,offer.Before,offer.Path);
                    if(role=="Search")
                    {
                        // Retain the exact, already verified file handles until idle or revocation.
                        // No interpreter starts during approval. Recheck membership at process start.
                        ScheduleRelease();
                        search=proof;
                        proof=null;
                    }
                    return;
                }
                finally {proof?.Dispose();}
            }
            if (components.ListPacks().Any(p => p.Role == role && p.Status == PackStatus.Registered))
                throw new ReadFailure("already_installed");
            ModelFiles.Space(PrepareComponents(), spec.Bytes + (512L << 20));
            foreground=null;
            ResetWorkers();
            await components.UpdatePackAsync(new(role, PackAction.Install, offer.Path), new Updates(report), ct);
            ct.ThrowIfCancellationRequested();
            WriteConsent(role, true, offer.Before);
        }
        finally { execution.Release(); }
    }

    public async Task SetEnabledAsync(string role, bool enabled, Action<string,long,long> report, CancellationToken ct)
    {
        await execution.WaitAsync(ct);
        try
        {
            _ = ModelPackages.ByRole(role);
            if(managedLibrary && enabled && role!="Search")throw new ReadFailure("incompatible_model");
            var prior = ReadConsent();
            foreground=null;
            ResetWorkers();
            if (enabled)
            {
                CheckWindows();
                if (role != "Search" && !prior.Search) throw new ReadFailure("model_unavailable");
                var pack = components.ListPacks().Single(p => p.Role == role);
                await components.UpdatePackAsync(new(role, pack.Status == PackStatus.Disabled ? PackAction.Enable :
                    PackAction.Verify), new Updates(report), ct);
            }
            ct.ThrowIfCancellationRequested();
            // Never inherit permission from a legacy component marker. Revocation is local and immediate.
            WriteConsent(role, enabled, prior.Revision);
        }
        finally { execution.Release(); }
    }

    string Location(string role)
    {
        _ = ModelPackages.ByRole(role);
        if (ReadConsent().External(role) is {} external)
        {
            if (Registered(external).Role!=role) throw new ReadFailure("invalid_model");
            return external;
        }
        var root = Path.Combine(ComponentHome, "Components");
        var current = Encoding.ASCII.GetString(ModelFiles.Read(Path.Combine(root, role + ".current"), 36));
        if (!current.StartsWith("on:", StringComparison.Ordinal) || !Guid.TryParseExact(current[3..], "N", out _))
            throw new ReadFailure("model_unavailable");
        return ModelFiles.Check(Path.Combine(root, role + "-" + current[3..]));
    }

    static void CheckWindows()
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new ReadFailure("unsupported_platform");
    }
}
