using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

/// <summary>Explicit preview, new library only, atomic publication after a closed-library recheck.</summary>
public sealed class MigrateLibrary(string workerPath, string expectedSha256, IPreviewEncoder encoder,
    Func<byte[][], byte[]> contact) : ILegacyMigration
{
    sealed record Offer(string Token, string Folder, MigrateIdentity Identity, LegacySnapshot Snapshot,
        long Until);
    sealed record Completed(string Ticket, string RequestHash, MigrationResult Result, string ReceiptHash);
    readonly SemaphoreSlim gate = new(1, 1);
    Offer? pending;
    Completed? completed;

    internal static string Operation() => Guid.NewGuid().ToString("N");
    static string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    static bool Eligible(LegacyRoot root) => root is { State: "active", Phase: "complete", Hidden: false } &&
        MigrateRoots.Local(root.Path) && root.Identity.Length >= 64 && root.Identity.Length % 32 == 0;

    static HashSet<string> Warnings(LegacySnapshot legacy)
    {
        HashSet<string> values = ["keep_legacy_history", "rebuild_indexes"];
        if (legacy.Roots.Any(r => !Eligible(r))) values.Add("unavailable_roots");
        if (legacy.Presets.Any(p => p.Enabled)) values.Add("presets_disabled");
        if (legacy.History is { Units: > 0 } or { Relations: > 0 } or { WorkshopRuns: > 0 } or { Recipes: > 0 }
            or { Deliveries: > 0 }) values.Add("legacy_only_records");
        if (legacy.Rules.Any(r => r.Action == "pause")) values.Add("paused_as_excluded");
        return values;
    }

    public Task<MigrationPlan> InspectAsync(string sourceFolder, CancellationToken ct) => Task.Run(async () =>
    {
        await gate.WaitAsync(ct);
        try
        {
            pending = null;
            using var source = new MigrateSource(sourceFolder);
            var verified = await source.VerifyAsync(ct);
            var data = await source.ReadAsync(verified, ct);
            if (data.Roots.Any(s => s.Label.Any(c => char.IsControl(c) ||
                char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) || !MigrateRoots.Local(s.Path)))
                throw new ReadFailure("invalid_legacy");
            var roots = data.Roots.Select(s => new MigrationRoot(s.Id, s.Label, s.Path, s.State, s.Assets,
                Eligible(s))).ToArray();
            var plan = new MigrationPlan(Operation(), verified.Owner, verified.Bytes, verified.Backup, roots,
                roots.Sum(s => s.Assets), data.Favorites.Length, data.Basket.Length, data.Scenes.Length,
                data.Notes.Length, data.Presets.Length, data.Rules.Length, data.Rights.Length, Warnings(data).Order().ToArray());
            ct.ThrowIfCancellationRequested();
            pending = new(plan.Ticket, source.Folder, verified, data, Environment.TickCount64 + 900_000);
            return plan;
        }
        finally { gate.Release(); }
    }, ct);

    public Task<MigrationResult> ImportAsync(string ticket, string parent, string[] approvedSourceIds, CancellationToken ct)
    {
        if (approvedSourceIds == null || approvedSourceIds.Length > 4096 || approvedSourceIds.Any(string.IsNullOrWhiteSpace))
            throw new ReadFailure("invalid_input");
        string[] selected = approvedSourceIds.Order(StringComparer.Ordinal).ToArray();
        if (selected.Distinct().Count() != selected.Length) throw new ReadFailure("invalid_input");
        return Task.Run(async () =>
        {
            await gate.WaitAsync(ct);
            try
            {
                string target = FileIdentity.Plain(parent);
                string request = Hash(new { target, selected });
                if (completed is { } last && last.Ticket == ticket)
                {
                    if (request != last.RequestHash) throw new ReadFailure("operation_mismatch");
                    var choice = new ManagedHomes(target, target).Reconnect(last.Result.Folder);
                    if (choice.ExistingId != last.Result.LibraryId || Digest(last.Result.Receipt) != last.ReceiptHash)
                        throw new ReadFailure("reconcile_required");
                    return last.Result with { Warnings = [..last.Result.Warnings] };
                }
                if (pending is not { } entry || entry.Token != ticket || entry.Until <= Environment.TickCount64)
                    throw new ReadFailure("stale_snapshot");
                var allowed = entry.Snapshot.Roots.Where(Eligible).ToDictionary(s => s.Id, StringComparer.Ordinal);
                if (!selected.All(allowed.ContainsKey)) throw new ReadFailure("not_available");
                var approved = selected.Select(s => allowed[s]).ToArray();
                using var source = new MigrateSource(entry.Folder);
                if (await source.VerifyAsync(ct) != entry.Identity) throw new ReadFailure("source_changed");
                using var pin = FileIdentity.DirectoryHandle(target);
                FileIdentity.Inspect(pin, target, true);
                var final = new ManagedHomes(target, target).Suggest(target);
                var files = new LocalSources();
                if (files.Overlaps(entry.Folder, final.Folder) || entry.Snapshot.Roots.Any(r =>
                    MigrateRoots.Local(r.Path) && files.Overlaps(final.Folder, r.Path)))
                    throw new ReadFailure("overlap");
                if (final.FreeBytes < (81L << 30) + entry.Identity.Bytes) throw new ReadFailure("storage_budget");
                ct.ThrowIfCancellationRequested();
                pending = null;
                var result = await PublishAsync(entry, source, target, final.Folder, approved, ct);
                completed = new(ticket, request, result, Digest(result.Receipt));
                return result with { Warnings = [..result.Warnings] };
            }
            finally { gate.Release(); }
        }, ct);
    }

    static string Digest(string path)
    {
        using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        FileIdentity.Inspect(input.SafeFileHandle, path, false);
        if (input.Length > (16 << 20)) throw new ReadFailure("over_budget");
        return Convert.ToHexString(SHA256.HashData(input));
    }

    async Task<MigrationResult> PublishAsync(Offer plan, MigrateSource source, string target, string destination,
        LegacyRoot[] selected, CancellationToken ct)
    {
        var warnings = Warnings(plan.Snapshot);
        if (selected.Length != plan.Snapshot.Roots.Length) warnings.Add("unselected_sources");
        string staging = Path.Combine(target, "Migration-" + plan.Token + ".pending");
        if (selected.Any(s => new LocalSources().Overlaps(staging, s.Path))) throw new ReadFailure("overlap");
        FileIdentity.Create(staging);
        var homes = new ManagedHomes(staging, staging);
        var fresh = homes.Suggest(staging);
        using var stagePin = FileIdentity.DirectoryHandle(FileIdentity.Plain(staging));
        var stageId = FileIdentity.Inspect(stagePin, staging, true);
        MigrationResult result;
        const string report = "MigrationSummary.json";
        string digest;
        string selectionHash;
        string directoryId;
        await using (var session = await ManagedSession.OpenAsync(fresh, workerPath, expectedSha256, encoder, contact, ct))
        {
            directoryId = new LocalSources().RootIdentity(session.Home);
            var roots = new MigrateRoots(session, plan.Snapshot, warnings);
            foreach (var root in selected) await roots.LinkAsync(root, ct);
            roots.Bind(ct);
            var decisions = new MigrateDecisions(session, plan.Snapshot, roots, warnings);
            await decisions.ApplyAsync(ct);
            roots.Recheck(ct);
            var active = session.Catalog.Snapshot();
            if (active.Roots.Length != selected.Length || active.Assets.Any(a => a.State == "pending"))
                throw new ReadFailure("invalid_migration");
            selectionHash = Hash(new { Data = session.Selections.Get(), Notes = session.Selections.Notes() });
            result = new(destination, session.LibraryId, Path.Combine(destination, report), selected.Length,
                active.Assets.Length, decisions.Favorites, decisions.Basket, decisions.Scenes, decisions.Notes,
                decisions.Presets, roots.ImportedRules, decisions.Rights, warnings.Order().ToArray());
            string file = Path.Combine(session.Home, report);
            await using (var stream = File.Open(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, new
                {
                    Format = 1, Prior = new { plan.Identity.Owner, plan.Identity.Sha256, plan.Identity.Backup },
                    Current = result.LibraryId, result.Linked, result.Assets, result.Favorites, result.Basket,
                    result.Scenes, decisions.MissingChoices, result.Notes, result.Presets, result.PackRules,
                    decisions.Covers, result.Rights, result.Warnings, LegacyCounts = plan.Snapshot.History,
                    PriorChecks = plan.Snapshot.Checks, SourceReview = plan.Snapshot.Roots.Select(r => new
                    {
                        r.Label, r.State, r.Assets, Reconnected = selected.Any(s => s.Id == r.Id)
                    })
                }, cancellationToken: ct);
                stream.Flush(true);
            }
            digest = Digest(file);
            session.Backups.RegisterMigration(digest);
        }
        // Reopen only the new, private staging database. No catalog can own both files.
        using (var reopened = new LibraryDatabase(Path.Combine(fresh.Folder, "Catalog"), result.LibraryId, false))
        {
            var selections = new SelectionStore(reopened);
            var stored = new CatalogStore(reopened).Snapshot();
            var presets = new PresetStore(reopened).All();
            if (stored.Assets.Length != result.Assets || stored.Roots.Length != result.Linked ||
                Hash(new { Data = selections.Get(), Notes = selections.Notes() }) != selectionHash ||
                presets.Length != result.Presets || presets.Any(p => p.Enabled))
                throw new ReadFailure("invalid_migration");
        }
        source.Recheck();
        if (FileIdentity.Inspect(stagePin, staging, true).Value != stageId.Value ||
            new LocalSources().RootIdentity(fresh.Folder) != directoryId ||
            Digest(Path.Combine(fresh.Folder, report)) != digest ||
            Directory.EnumerateFileSystemEntries(staging).Count() != 1 || Path.Exists(destination))
            throw new ReadFailure("conflict");
        ct.ThrowIfCancellationRequested();
        ArchiveFiles.Publish(fresh.Folder, directoryId, destination);
        if (new ManagedHomes(target, target).Reconnect(destination).ExistingId != result.LibraryId ||
            new LocalSources().RootIdentity(destination) != directoryId || Digest(result.Receipt) != digest)
            throw new ReadFailure("reconcile_required");
        // Remove only the now-empty, identity-checked staging parent. No recursive cleanup after failures.
        stagePin.Dispose();
        if (new LocalSources().RootIdentity(staging) == stageId.Value && !Directory.EnumerateFileSystemEntries(staging).Any())
            Directory.Delete(staging, false);
        return result;
    }
}
