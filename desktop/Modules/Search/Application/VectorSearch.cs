using System.Security.Cryptography;
using System.Text;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Models.Contracts;
using SceneTrove.Modules.Preview.Contracts;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Modules.Search.Domain;
namespace SceneTrove.Modules.Search.Application;

public sealed partial class VectorSearch(IModelService models, IVectorStore store, IPreviewPolicy previews) : IVectorSearch
{
    public VectorState Inspect() => store.Inspect();
    public bool Available(VectorGeneration generation, CatalogStamp stamp)
    {
        if (generation.Scope != VectorScope.From(stamp) || generation.Documents != generation.Eligible)
            return false;
        try
        {
            var profile = models.Resolve(generation.ProfileId, generation.CaptionSpace != null);
            return profile.Reader(generation.Space) != null &&
                (generation.CaptionSpace == null || profile.CaptionSignature == generation.CaptionSpace);
        }
        catch (ReadFailure) { return false; }
    }
    ModelSpace Reader(VectorGeneration generation) =>
        models.Resolve(generation.ProfileId, generation.CaptionSpace != null).Reader(generation.Space)
            ?? throw new ReadFailure("incompatible_model");

    static string Key(string recipe, string purpose, ReadOnlySpan<byte> input)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(recipe + "\n" + purpose + "\n"));
        hash.AppendData(input);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    void ValidateImage(byte[] png)
    {
        if (previews.Check(png, false) is { } problem) throw new ReadFailure(problem);
        if (!png.AsSpan().EndsWith(new byte[] { 0,0,0,0,73,69,78,68,174,66,96,130 }))
            throw new ReadFailure("invalid_preview");
    }

    async Task<(string Key, Analysis Value)> AnalyzeAsync(ModelSpace model, byte[] png, CancellationToken ct)
    {
        var key = Key(model.CaptionSignature, "description-1", png);
        if (store.LoadAnalysis(key) is { } result) return (key, result);
        result = await models.DescribeAsync(model, png, ct);
        ct.ThrowIfCancellationRequested();
        store.SaveAnalysis(key, result);
        return (key, result);
    }

    public async Task<Analysis> DescribeAsync(byte[] png, CancellationToken ct)
    {
        ValidateImage(png);
        var profile = models.Resolve("gem", true);
        await models.PrepareAsync(profile, true, true, ct);
        return (await AnalyzeAsync(profile, png, ct)).Value;
    }

    async Task<string> EmbedAsync(ModelSpace profile, string? text, byte[]? png, CancellationToken ct, string? title = null)
    {
        var key = text == null ? Key(profile.Signature, "png-1", png!) :
            profile.Id == "gem.cuda" ? Key(profile.Signature, "doc-1", Encoding.UTF8.GetBytes(text)) :
            Key(profile.Signature, "doc-2", System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { title, text }));
        if (store.LoadVector(key) != null) return key;
        var row = text == null
            ? await models.EncodeAsync(profile, EncodingRole.Pictures, [], [png!], true, ct)
            : await models.EncodeAsync(profile, EncodingRole.Documents, [text], [], true, ct, title == null ? null : [title]);
        ct.ThrowIfCancellationRequested();
        store.SaveVector(key, row[0]);
        return key;
    }

    public async Task BuildAsync(CatalogStamp stamp, ModelSpace profile, bool captions, CatalogItem[] items,
        Func<CatalogItem,CancellationToken,Task<VectorInput>> input, Func<CancellationToken,Task> recheck,
        Action<string,long,long> report, CancellationToken ct)
    {
        if (items.Length == 0) throw new ReadFailure("empty_scope");
        if (profile.Prior) throw new ReadFailure("incompatible_model");
        var revision = models.Inventory().Revision;
        report("verify", 0, 1);
        await models.PrepareAsync(profile, captions, true, ct);
        await recheck(ct);
        var epoch = store.Inspect().Epoch;
        var pending = store.Start(VectorScope.From(stamp), profile, captions, items.Length);
        report("index", 0, items.Length);
        for (int i = 0; i < items.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            await recheck(ct);
            var row = await input(items[i], ct);
            var item = row.Item;
            if (item != items[i]) throw new ReadFailure("stale_snapshot");
            Analysis? analysis = null;
            string? image = null, caption = null;
            if (row.Png.Length > 0)
            {
                ValidateImage(row.Png);
                if (captions && row.ConfirmedName == null && item.Form == "unknown")
                    (caption, analysis) = await AnalyzeAsync(profile, row.Png, ct);
                image = await EmbedAsync(profile, null, row.Png, ct);
            }
            var angles = new List<IndexedAngle>();
            if (row.Views is {Length:>3}) throw new ReadFailure("invalid_input");
            foreach (var angle in row.Views ?? [])
            {
                if (angle.Orbit is not (0 or 120 or 240)) throw new ReadFailure("invalid_input");
                ValidateImage(angle.Png);
                var key = await EmbedAsync(profile, null, angle.Png, ct);
                if (key != image && !angles.Any(a => a.Key == key)) angles.Add(new(angle.Orbit, key));
            }
            string[]? clues = analysis == null ? null : [analysis.Subject, analysis.Part, analysis.Colors,
                analysis.Materials, analysis.Wear, analysis.Structure, analysis.Style];
            bool previous = profile.Id == "gem.cuda";
            string? title = previous ? null : VectorText.Title(item.Name, row.ConfirmedName);
            var terms = previous || string.IsNullOrWhiteSpace(row.Terms) ? null :
                string.Concat(row.Terms.EnumerateRunes().Take(160)).Replace("<|", "＜|", StringComparison.Ordinal);
            var text = previous
                ? VectorText.Describe(item.Name, row.ConfirmedName, item.Kind, item.Components,
                    row.Facts?.WidthMm, row.Facts?.DepthMm, item.HeightMm, clues)
                : VectorText.Body(item.Name, item.Kind, item.Components, row.Facts?.WidthMm, row.Facts?.DepthMm,
                    item.HeightMm, item.FileFormat ?? row.Facts?.Format, terms, clues);
            var subject = analysis is { Subject: not "不确定" }
                ? VectorText.Attributes([analysis.Subject, analysis.Part, analysis.Structure])
                : row.ConfirmedName != null || item.Form != "unknown" ? (previous ? text : title + "\n" + text) : VectorText.Words(item.Name);
            var document = await EmbedAsync(profile, text, null, ct, title);
            await recheck(ct);
            store.Stage(pending.Id, i, new(item.AssetId, item.Revision, document, image, caption,
                string.Concat(subject.EnumerateRunes().Take(180)),
                new(row.ConfirmedName, image == null ? null : "source_preview", angles.ToArray(), terms)));
            report("index", i + 1, items.Length);
        }
        // Publishing binds both lanes, the provider and the effective catalog in one operation.
        await recheck(ct);
        if (models.Inventory().Revision != revision || models.Resolve(profile.Id, captions) != profile)
            throw new ReadFailure("incompatible_model");
        ct.ThrowIfCancellationRequested();
        store.Publish(pending.Id, epoch, ct);
    }

    public async Task RollbackAsync(CatalogStamp stamp, Func<CancellationToken,Task> recheck, CancellationToken ct)
    {
        var state = store.Inspect();
        if (state.Previous is not { } prior || !Available(prior, stamp))
            throw new ReadFailure("stale_snapshot");
        bool captions = prior.CaptionSpace != null;
        var profile = Reader(prior);
        await models.PrepareAsync(profile, captions, false, ct);
        await recheck(ct);
        if (!Available(prior, stamp)) throw new ReadFailure("incompatible_model");
        ct.ThrowIfCancellationRequested();
        store.Rollback(prior.Id, state.Epoch, ct);
    }

    public void Dispose() => store.Dispose();
}
