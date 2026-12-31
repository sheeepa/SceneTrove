using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Selection.Contracts;

namespace SceneTrove.StudioHost;

internal sealed class MigrateDecisions(ManagedSession session, LegacySnapshot legacy, MigrateRoots roots,
    HashSet<string> warnings)
{
    internal int Favorites { get; private set; }
    internal int Basket { get; private set; }
    internal int Notes { get; private set; }
    internal int Scenes { get; private set; }
    internal int Covers { get; private set; }
    internal int Presets { get; private set; }
    internal int Rights { get; private set; }
    internal int MissingChoices { get; private set; }

    static string Digest<T>(T payload) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));

    AssetReference[] Members(LegacyMark[] marks)
    {
        var entries = new List<AssetReference>();
        foreach (var mark in marks)
        {
            var item = roots.Mapped(mark.Asset, mark.Evidence);
            if (item == null || !item.Entry) { warnings.Add("review_members"); continue; }
            entries.Add(item.Reference(session.LibraryId));
        }
        return entries.ToArray();
    }

    void Selection(CancellationToken ct)
    {
        var favorites = Members(legacy.Favorites);
        var basket = Members(legacy.Basket);
        var choices = legacy.Entries.ToLookup(e => e.Scene);
        var plans = new List<SceneRecord>();
        foreach (var scene in legacy.Scenes)
        {
            ct.ThrowIfCancellationRequested();
            var items = new List<SelectionEntry>();
            foreach (var choice in choices[scene.Id])
            {
                var verified = choice.Revision == null ? null : roots.Mapped(choice.Asset, choice.Evidence, choice.Revision);
                if (verified is not { Entry: true })
                {
                    // Preserve the place and note, never transfer approval to an unproved revision.
                    MissingChoices++;
                    warnings.Add("review_choices");
                    items.Add(new(choice.Entry, null, false, choice.Note));
                }
                else items.Add(new(choice.Entry, verified.Reference(session.LibraryId), choice.Chosen, choice.Note));
            }
            if (items.Count is < 1 or > 512 || scene.Revision <= 0 || string.IsNullOrWhiteSpace(scene.Name))
                throw new ReadFailure("invalid_legacy");
            plans.Add(new(scene.Id, scene.Name, scene.Note, scene.Revision, items.ToArray(), scene.File));
        }
        Favorites = favorites.Length;
        Basket = basket.Length;
        Scenes = plans.Count;
        if (Favorites + Basket + Scenes == 0) return;
        var records = new SelectionRecord(Basket > 0 ? 1 : 0, Favorites > 0 ? 1 : 0,
            basket, favorites, plans.ToArray());
        // A migration does not generate an approval or authorize delivery.
        session.Selections.Save(session.Catalog.Snapshot().Stamp, SelectionRecord.Empty, records, 1,
            [], MigrateLibrary.Operation(), Digest(records));
    }

    void Annotations(CancellationToken ct)
    {
        var mapped = new List<Annotation>();
        foreach (var note in legacy.Notes)
        {
            ct.ThrowIfCancellationRequested();
            var item = roots.Mapped(note.Asset, note.Evidence);
            if (item == null || note.Form is not ("whole" or "part" or "group" or "unknown"))
            {
                warnings.Add("review_annotations");
                continue;
            }
            mapped.Add(new(item.Reference(session.LibraryId), note.Note, note.Form));
        }
        Notes = mapped.Count;
        if (Notes == 0) return;
        var change = new Annotations(1, mapped.ToArray());
        session.Selections.Annotate(session.Catalog.Snapshot().Stamp, change,
            true, MigrateLibrary.Operation(), Digest(change));
    }

    async Task LicensesAsync(CancellationToken ct)
    {
        foreach (var group in legacy.Rights.GroupBy(r => r.Asset))
        {
            ct.ThrowIfCancellationRequested();
            var item = roots.Mapped(group.Key);
            if (item == null) { warnings.Add("review_rights"); continue; }
            var claims = group.OrderBy(r => r.Pack).ToArray();
            var origin = claims[0];
            bool valid = claims.All(c => c.Uses.Length == 5 && c.Uses.All(v => v is '?' or '-' or '+'));
            bool conflict = !valid || claims.Skip(1).Any(c =>
                c.Uses.Zip(origin.Uses).Any(p => p.First != '?' && p.Second != '?' && p.First != p.Second));
            // Prior purposes were browse, project, presentation, redistribution and training.
            // A project-use grant alone cannot authorize creating or repairing file copies.
            bool sufficient = !conflict && !string.IsNullOrWhiteSpace(origin.License) &&
                !string.IsNullOrWhiteSpace(origin.Proof);
            string Decide(int index) => !valid ? "unknown" :
                claims.Any(c => c.Uses[index] == '-') ? "no" :
                sufficient && origin.Uses[index] == '+' ? "yes" : "unknown";
            string use = Decide(1);
            if (!sufficient || use == "yes" || origin.Uses[0] != '?' || origin.Uses[2] != '?' || origin.Uses[4] != '?')
                warnings.Add("review_rights");
            await session.Rights.SaveAsync(new UsageRights(item.Reference(session.LibraryId), origin.Site,
                origin.Author, origin.License, origin.Proof, use, use == "no" ? "no" : "unknown", Decide(3)), null,
                MigrateLibrary.Operation(), ct);
            Rights++;
        }
    }

    void Pins(CancellationToken ct)
    {
        foreach (var group in legacy.Covers.Select(c => roots.Mapped(c.Asset, c.Evidence)).GroupBy(a => a?.PackId))
        {
            ct.ThrowIfCancellationRequested();
            var snapshot = session.Catalog.Snapshot();
            var pack = snapshot.Packs.SingleOrDefault(p => p.Id == group.Key);
            if (group.Count() != 1 || group.First() is not { Thumbnail: not null } item || pack == null)
            { warnings.Add("review_covers"); continue; }
            session.Catalog.PinCover(pack, item, snapshot.Stamp, MigrateLibrary.Operation());
            Covers++;
        }
    }

    async Task CheckPresetsAsync(CancellationToken ct)
    {
        var presets = session.Ports.Presets;
        foreach (var old in legacy.Presets)
        {
            ct.ThrowIfCancellationRequested();
            if (presets == null || !SHA256.HashData(Encoding.UTF8.GetBytes(old.Document)).AsSpan().SequenceEqual(old.Digest))
            { warnings.Add("review_presets"); continue; }
            CheckPackage descriptor;
            try { descriptor = (await presets.PreviewExtensionAsync(old.Document, ct)).Info; }
            catch (CoreError error) when (error.Code is "InvalidInput" or "CapabilityDenied")
            { warnings.Add("review_presets"); continue; }
            if (descriptor.Id != old.Id || descriptor.Publisher != old.Publisher || descriptor.Version != old.Version ||
                descriptor.Digest != Convert.ToHexStringLower(old.Digest))
            { warnings.Add("review_presets"); continue; }
            await presets.SetExtensionAsync(old.Id, "0", "install", old.Document, MigrateLibrary.Operation(), ct);
            Presets++;
            if (old.Enabled) warnings.Add("presets_disabled");
        }
        if (presets != null)
        {
            var installed = (await presets.ValidatorsAsync(ct)).Items;
            if (installed.Length != Presets || installed.Any(p => p.Enabled)) throw new ReadFailure("invalid_migration");
        }
    }

    internal async Task ApplyAsync(CancellationToken ct)
    {
        Selection(ct);
        Annotations(ct);
        await LicensesAsync(ct);
        Pins(ct);
        await CheckPresetsAsync(ct);
    }
}
