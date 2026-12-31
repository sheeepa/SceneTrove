using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Application;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.StudioHost;

internal sealed class MigrateRoots(ManagedSession session, LegacySnapshot legacy, HashSet<string> warnings)
{
    readonly LocalSources files = new();
    readonly Dictionary<string, string> roots = new(StringComparer.Ordinal);
    readonly Dictionary<string, StoredAsset> verified = new(StringComparer.Ordinal);
    readonly Dictionary<string, LegacyAsset> prior = legacy.Assets.ToDictionary(a => a.Id, StringComparer.Ordinal);

    internal int ImportedRules { get; private set; }

    internal static bool Local(string path) => Path.IsPathFullyQualified(path) && Path.GetPathRoot(path) is { Length: 3 }
        && char.IsAsciiLetter(path[0]) && path[1] == ':' && !path.AsSpan(2).Contains(':') &&
        !path.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format) &&
        path == Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) &&
        path.Length > 3 && path[3..].Split(Path.DirectorySeparatorChar).All(IsSegment);
    static bool IsSegment(string segment) => segment is not ("" or "." or "..") &&
        !segment.Any(char.IsControl) && !segment.EndsWith(' ') && !segment.EndsWith('.') &&
        segment.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) < 0;

    static string Folder(string path)
    {
        if (path.Length == 0) return "";
        if (!path.EndsWith('/') || !path[..^1].Split('/').All(IsSegment)) throw new ReadFailure("invalid_legacy");
        return path[..^1];
    }

    static string Group(string path)
    {
        if (path.Equals("Content", StringComparison.OrdinalIgnoreCase)) return "";
        return path.EndsWith("/Content", StringComparison.OrdinalIgnoreCase) ? path[..^8] : path;
    }

    static bool Anchor(string root, string folder, byte[] expected)
    {
        try
        {
            var path = FileIdentity.Plain(Path.Combine(root, folder));
            using var pin = FileIdentity.DirectoryHandle(path);
            FileIdentity.Inspect(pin, path, true);
            return LegacyEvidence.DirectoryIdentity(pin).AsSpan().SequenceEqual(expected);
        }
        catch (Exception e) when (e is ReadFailure or IOException or UnauthorizedAccessException) { return false; }
    }

    PackSettings Settings(LegacyRoot root)
    {
        var settings = new PackSettings(0, [], null, null);
        var rows = legacy.Rules.Where(r => r.Source == root.Id).ToArray();
        foreach (var rule in rows)
        {
            string path = Folder(rule.Folder);
            string value = rule.Value;
            string action = rule.Action;
            if (action is "pause" or "exclude")
            {
                // No persistent pre-migration listing exists in the new library. Never
                // enumerate the old paused assets to manufacture such a listing.
                if (action == "pause") warnings.Add("paused_as_excluded");
                if (path.Length == 0) throw new ReadFailure("legacy_scope");
                settings = PackPlanner.Adjust(settings, root.Watch, new("exclude", path, ""));
                continue;
            }
            if (action == "single")
            {
                settings = PackPlanner.Adjust(settings, root.Watch, new("single", "", ""));
                continue;
            }
            if (action is not ("rename" or "type" or "hide" or "merge" or "split" or "root"))
                throw new ReadFailure("legacy_scope");
            if (rows.Any(r => r.Action is "pause" or "exclude" && rule.Folder.StartsWith(r.Folder,
                StringComparison.Ordinal)) || !Anchor(root.Path, path, rule.Anchor))
            {
                warnings.Add("pack_rule_review");
                continue;
            }
            if (action == "merge")
            {
                string target = Folder(value);
                if (rows.Any(r => r.Action is "pause" or "exclude" && value.StartsWith(r.Folder,
                    StringComparison.Ordinal)) || !Anchor(root.Path, target, rule.Peer))
                {
                    warnings.Add("pack_rule_review");
                    continue;
                }
                value = Group(target);
            }
            if (action is not ("split" or "root")) path = Group(path);
            var id = files.RootIdentity(Path.Combine(root.Path, path));
            try { settings = PackPlanner.Adjust(settings, root.Watch, new(action, path, value, id)); }
            catch (ReadFailure failure) when (failure.Code == "invalid_input") { warnings.Add("pack_rule_review"); }
        }
        return new(1, settings.Rules, null, null);
    }

    internal async Task LinkAsync(LegacyRoot priorRoot, CancellationToken ct)
    {
        var pins = new Stack<IDisposable>();
        try
        {
            if (!MigrateSource.Chain(priorRoot.Path, pins).AsSpan().SequenceEqual(priorRoot.Identity))
                throw new ReadFailure("legacy_source_changed");
            var source = session.Ports.Sources;
            var check = await source.CheckAsync(priorRoot.Path, ct);
            var added = await source.LinkAsync(check.Ticket, ct);
            roots.Add(priorRoot.Id, added.SourceId);
            var view = session.Catalog.Snapshot();
            var root = view.Roots.Single(r => r.Id == added.SourceId);
            var settings = Settings(priorRoot);
            if (settings.Rules.Length > 0 || !priorRoot.Watch)
            {
                // Apply original restrictions before the first discovery pass.
                session.Catalog.SaveSettings(root, settings, priorRoot.Watch, view.Stamp, MigrateLibrary.Operation());
                ImportedRules += settings.Rules.Length;
            }
            var current = (await source.SourcesAsync(ct)).Items.Single(i => i.SourceId == added.SourceId);
            var scan = await source.StartScanAsync(current, MigrateLibrary.Operation(), ct);
            while (scan.Phase == "scanning")
            {
                ArchiveFiles.Space(session.Home, 16L << 20);
                scan = await source.AdvanceAsync(scan, false, ct);
            }
            if (scan.Phase != "complete") throw new ReadFailure("legacy_scan_incomplete");
            if (scan.Blocked > 0) warnings.Add("blocked_assets");
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                ArchiveFiles.Space(session.Home, 32L << 20);
                if ((await source.ParseAsync(scan.SourceId, scan.Revision, ct)).Completed == 0) break;
            }
        }
        finally { while (pins.TryPop(out var pin)) pin.Dispose(); }
    }

    static bool Matches(LinkedRoot root, StoredAsset current, LegacyAsset old)
    {
        if (current.File.Bytes != old.Bytes || current.Kind != old.Kind ||
            old.Digest != null && !string.Equals(current.File.Sha256, old.Digest, StringComparison.OrdinalIgnoreCase) ||
            !old.Key.Split('/').All(IsSegment)) return false;
        string file = Path.Combine(root.Path, old.Key);
        var pins = new Stack<IDisposable>();
        try
        {
            MigrateSource.Chain(Path.GetDirectoryName(file)!, pins);
            using var handle = File.OpenHandle(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            var info = FileIdentity.Inspect(handle, file, false);
            if (info.Value != current.File.Identity || info.Modified != current.File.Modified || info.Length != old.Bytes)
                throw new ReadFailure("source_changed");
            return LegacyEvidence.Stamp(handle, info.Length).AsSpan().SequenceEqual(old.Evidence);
        }
        finally { while (pins.TryPop(out var pin)) pin.Dispose(); }
    }

    internal void Bind(CancellationToken ct)
    {
        var view = session.Catalog.Snapshot();
        var entries = view.Assets.ToDictionary(a => (a.SourceId, a.File.Key));
        var linked = view.Roots.ToDictionary(r => r.Id);
        var deps = legacy.Dependencies.ToLookup(d => d.Asset);
        foreach (var asset in prior.Values)
        {
            ct.ThrowIfCancellationRequested();
            if (!roots.TryGetValue(asset.Source, out var rootId) ||
                !entries.TryGetValue((rootId, asset.Key), out var item) ||
                !Matches(linked[rootId], item, asset)) continue;
            var facts = session.Catalog.Facts(item);
            if (facts == null || facts.Kind == "unverified") continue;
            var old = deps[asset.Id].ToArray();
            if (old.Length != facts.References.Length || !old.Zip(facts.References).All(pair =>
                pair.First.Key == pair.Second.Key && pair.First.Role == pair.Second.Role &&
                pair.Second.Available && pair.First.Digest != null && pair.First.Digest == pair.Second.Sha256))
                continue;
            verified.Add(asset.Id, item);
        }
    }

    internal StoredAsset? Mapped(string id, byte[]? evidence = null, long? revision = null)
    {
        if (!verified.TryGetValue(id, out var current) || !prior.TryGetValue(id, out var old) ||
            evidence != null && !evidence.AsSpan().SequenceEqual(old.Evidence) ||
            revision != null && revision != old.Revision) return null;
        return current;
    }

    internal void Recheck(CancellationToken ct)
    {
        var view = session.Catalog.Snapshot();
        var linked = view.Roots.ToDictionary(r => r.Id);
        var filesByKey = view.Assets.ToDictionary(a => (a.SourceId, a.File.Key));
        foreach (var root in legacy.Roots.Where(r => roots.ContainsKey(r.Id)))
        {
            var pins = new Stack<IDisposable>();
            try
            {
                if (!MigrateSource.Chain(root.Path, pins).AsSpan().SequenceEqual(root.Identity))
                    throw new ReadFailure("legacy_source_changed");
            }
            finally { while (pins.TryPop(out var pin)) pin.Dispose(); }
        }
        foreach (var (id, item) in verified)
        {
            ct.ThrowIfCancellationRequested();
            var root = linked[item.SourceId];
            if (!Matches(root, item, prior[id])) throw new ReadFailure("source_changed");
            var facts = session.Catalog.Facts(item) ?? throw new ReadFailure("stale_snapshot");
            foreach (var edge in facts.References)
                if (!filesByKey.TryGetValue((root.Id, edge.Key), out var file) || !files.Unchanged(root, file.File))
                    throw new ReadFailure("source_changed");
        }
    }
}
