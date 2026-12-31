using SceneTrove.Kernel;
using SceneTrove.Modules.Models.Contracts;
using SceneTrove.Modules.Models.Domain;
namespace SceneTrove.Modules.Models.Application;

public sealed class ModelService(IModelRuntime runtime) : IModelService, IForegroundAccess
{
    public bool EditorAllowed=>runtime is IForegroundAccess {EditorAllowed:true};
    public Action ReviewEditor(bool allow)=>(runtime as IForegroundAccess ??
        throw new ReadFailure("not_available")).ReviewEditor(allow);
    public string LibraryId => runtime.LibraryId;
    public ModelInventory Inventory() => runtime.Inventory();

    public ModelSpace Resolve(string profileId, bool captions)
    {
        var inventory = Inventory();
        if (!inventory.Components.Any(c => c.Enabled && c.Role == "Search") ||
            captions && !inventory.Components.Any(c => c.Enabled && c.Role == "Caption"))
            throw new ReadFailure("model_unavailable");
        var profile = inventory.Profiles.SingleOrDefault(p => p.Id == profileId);
        return profile ?? throw new ReadFailure("incompatible_model");
    }

    public Task<ImportOffer> InspectAsync(string file, CancellationToken ct) => runtime.InspectAsync(file, ct);
    public Task InstallAsync(string ticket, Action<string,long,long> report, CancellationToken ct) =>
        runtime.InstallAsync(ticket, report, ct);
    public Task SetEnabledAsync(string role, bool enabled, Action<string,long,long> report, CancellationToken ct) =>
        runtime.SetEnabledAsync(role, enabled, report, ct);

    public Task PrepareAsync(ModelSpace profile, bool captions, bool background, CancellationToken ct)
    {
        var current = Resolve(profile.Id, captions);
        if ((background ? current : current.Reader(profile.Signature)) != profile)
            throw new ReadFailure("incompatible_model");
        return runtime.PrepareAsync(profile, captions, background, ct);
    }

    public async Task<float[][]> EncodeAsync(ModelSpace profile, EncodingRole role, string[] texts,
        byte[][] images, bool background, CancellationToken ct, string?[]? titles = null)
    {
        if (!Enum.IsDefined(role) || titles != null && (role != EncodingRole.Documents ||
            titles.Length != texts.Length || titles.Any(t => t != null && (string.IsNullOrWhiteSpace(t) ||
            t.EnumerateRunes().Count() > 256 || t.Any(char.IsControl))))) throw new ReadFailure("invalid_input");
        if (profile.Prior && background) throw new ReadFailure("incompatible_model");
        InferenceBudget.CheckBatch(role is EncodingRole.Pictures or EncodingRole.Combined, role != EncodingRole.Pictures,
            texts, images);
        var values = await runtime.EncodeAsync(profile, role, texts, images, background, ct, titles);
        ct.ThrowIfCancellationRequested();
        if (values.Length != Math.Max(texts.Length, images.Length) ||
            values.Any(v => v == null || !InferenceBudget.UnitVector(v))) throw new ReadFailure("invalid_embedding");
        return values;
    }

    public async Task<Analysis> DescribeAsync(ModelSpace profile, byte[] png, CancellationToken ct)
    {
        InferenceBudget.CheckBatch(true, false, [], [png]);
        var value = await runtime.DescribeAsync(profile, png, ct);
        ct.ThrowIfCancellationRequested();
        string[] fields = [value.Subject, value.Part, value.Colors, value.Materials, value.Wear, value.Structure, value.Style];
        if (value.Part is not ("整件" or "部件" or "组合" or "不确定") ||
            fields.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 120 || s.Any(char.IsControl)))
            throw new ReadFailure("invalid_description");
        return value;
    }

    public void Unload() => runtime.Unload();
    public ValueTask DisposeAsync() => runtime.DisposeAsync();
}
