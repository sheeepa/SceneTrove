using System.Globalization;
using System.Numerics;
using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;
using SceneTrove.Modules.Relations.Domain;

namespace SceneTrove.Modules.Relations.Application;

internal sealed partial class RelationIndex
{
    private static bool? SameMain(RelationFact first, RelationFact second) =>
        first.Bytes != null && second.Bytes != null && RelationKeys.Digest(first.Sha256) && RelationKeys.Digest(second.Sha256)
            ? first.Bytes == second.Bytes && RelationKeys.Same(first.Sha256, second.Sha256) : null;

    private bool? SameInputs(RelationFact first, RelationFact second)
    {
        if (RelationKeys.Unreal(first.RelativePath) || RelationKeys.Unreal(second.RelativePath) ||
            first.Truncated || second.Truncated || incomplete.Contains(first.Asset) || incomplete.Contains(second.Asset))
            return null;
        var a = first.ObservedInputs ?? first.Dependencies;
        var b = second.ObservedInputs ?? second.Dependencies;
        if (a.Any(d => d.State != "resolved" || !RelationKeys.Digest(d.ExpectedSha256)) ||
            b.Any(d => d.State != "resolved" || !RelationKeys.Digest(d.ExpectedSha256))) return null;
        return a.Length == b.Length &&
            a.Zip(b).All(pair => pair.First.Role == pair.Second.Role &&
                RelationKeys.Same(pair.First.ExpectedSha256, pair.Second.ExpectedSha256));
    }

    // Raw preview digests are identity hints. Hamming distance is only defined for tagged 64-bit dHash values.
    private static bool RelatedPreview(string? first, string? second)
    {
        if (RelationKeys.Same(first, second)) return true;
        static ulong? Read(string? value) => value is { Length: 22 } && value.StartsWith("dhash:", StringComparison.Ordinal)
            && ulong.TryParse(value.AsSpan(6), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var bits)
            ? bits : null;
        return Read(first) is { } a && Read(second) is { } b && BitOperations.PopCount(a ^ b) <= 6;
    }

    public IEnumerable<MatchFact> Suggestions(RelationFact root, CancellationToken ct, string? query = null)
    {
        var entries = new List<MatchFact>();
        foreach (var item in Current.Values)
        {
            ct.ThrowIfCancellationRequested();
            if (root.Asset == item.Asset || query != null && !item.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !item.RelativePath.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            var link = Links.For(root.Asset, item.Asset);
            var same = SameMain(root, item);
            string? evidence = same == true ? "identical"
                : string.Equals(root.Name, item.Name, StringComparison.OrdinalIgnoreCase)
                    ? root.Format != item.Format ? "otherFormat" : same == null ? "unverifiedName" : "sameName"
                : RelatedPreview(root.PreviewHash, item.PreviewHash) ? "similar"
                : link.Link != null ? "manual" : query != null ? "selected" : null;
            if (evidence != null)
                entries.Add(new(item, evidence, SameInputs(root, item), link.Link, link.Preferred, link.Declined));
        }
        return entries.OrderBy(m => m.Declined).ThenByDescending(m => m.Link != null)
            .ThenByDescending(m => m.Evidence == "identical").ThenBy(m => m.File.Asset.AssetId, StringComparer.Ordinal);
    }

    private IEnumerable<RevisionFact> History(RelationFact root) =>
        all.Values.Where(f => f.Asset.AssetId == root.Asset.AssetId && f.SourceId == root.SourceId)
            .OrderByDescending(f => f.Current).ThenByDescending(f => long.TryParse(f.Asset.Revision, out var n) ? n : 0)
            .Select(f => new RevisionFact(f, SameMain(root, f), SameInputs(root, f)));

    private IEnumerable<RelationUse> Uses(AssetReference asset) => source.Uses.Where(u => u.Asset == asset &&
        (u.Kind == "scene" || u.Kind == "host" && u.Verified));

    public VersionImpact Compare(AssetReference original, AssetReference candidate, CancellationToken ct)
    {
        var next = Require(candidate);
        if (!all.TryGetValue(original, out var old) || original == candidate ||
            !Current.Values.Any(f => f.Asset.AssetId == original.AssetId && f.SourceId == old.SourceId))
            throw new ReadFailure("not_available");
        var link = Links.For(original, candidate).Link;
        string relationship = original.AssetId == candidate.AssetId ? "revision" : link ??
            (SameMain(old, next) == true ? "identical" : RelatedPreview(old.PreviewHash, next.PreviewHash) ?
                "similar" : "unconfirmed");

        var warnings = new HashSet<string> { "host_coverage_unknown", "preview_only" };
        if (link == null && original.AssetId != candidate.AssetId) warnings.Add("not_linked");
        if (!old.Online || !next.Online) warnings.Add("offline");
        if (RelationKeys.Unreal(old.RelativePath) || RelationKeys.Unreal(next.RelativePath)) warnings.Add("host_required");
        var changes = new List<ChangeFact>();
        void Change(string field, object? first, object? second)
        {
            var before = Convert.ToString(first, CultureInfo.InvariantCulture);
            var after = Convert.ToString(second, CultureInfo.InvariantCulture);
            string state = first == null || second == null ? "unknown" : before == after ? "same" : "changed";
            changes.Add(new(field, first == null ? null : before, second == null ? null : after, state));
        }
        Change("format", old.Format, next.Format);
        Change("width_mm", old.WidthMm, next.WidthMm);
        Change("depth_mm", old.DepthMm, next.DepthMm);
        Change("height_mm", old.HeightMm, next.HeightMm);
        Change("slots", old.MaterialSlots, next.MaterialSlots);
        Change("slot_names", old.SlotNames == null ? null : string.Join(" · ", old.SlotNames),
            next.SlotNames == null ? null : string.Join(" · ", next.SlotNames));
        Change("bytes", old.Bytes, next.Bytes);
        static string? ShortDigest(string? value) => RelationKeys.Digest(value) ? value![..10] : null;
        changes.Add(new("primary", ShortDigest(old.Sha256), ShortDigest(next.Sha256),
            SameMain(old, next) switch { true => "same", false => "changed", null => "unknown" }));

        void CompareInputs(string field, bool images)
        {
            var a = (old.ObservedInputs ?? old.Dependencies).Where(d => !images || RelationKeys.Image(d.TargetKey)).ToArray();
            var b = (next.ObservedInputs ?? next.Dependencies).Where(d => !images || RelationKeys.Image(d.TargetKey)).ToArray();
            bool known = !(images && (RelationKeys.Unreal(old.RelativePath) || RelationKeys.Unreal(next.RelativePath))) &&
                !old.Truncated && !next.Truncated && !incomplete.Contains(old.Asset) && !incomplete.Contains(next.Asset) &&
                a.Concat(b).All(d => d.State == "resolved" && RelationKeys.Digest(d.ExpectedSha256));
            bool same = a.Length == b.Length && a.Zip(b).All(p => p.First.Role == p.Second.Role &&
                p.First.TargetKey == p.Second.TargetKey && RelationKeys.Same(p.First.ExpectedSha256, p.Second.ExpectedSha256));
            changes.Add(new(field, a.Length.ToString(CultureInfo.InvariantCulture), b.Length.ToString(CultureInfo.InvariantCulture),
                known ? same ? "same" : "changed" : "unknown"));
        }
        CompareInputs("textures", true);
        CompareInputs("dependencies", false);
        if (changes.Any(c => c.State == "unknown")) warnings.Add("unknown_values");
        var uses = Uses(original).Take(65).ToArray();
        var consumers = new List<RelationFact>();
        foreach (var file in Current.Values)
        {
            ct.ThrowIfCancellationRequested();
            if (file.Dependencies.Any(d => d.Target == original && d.State == "resolved")) consumers.Add(file);
            if (consumers.Count > 64) break;
        }
        if (source.Truncated || incomplete.Count > 0 || uses.Length > 64 || consumers.Count > 64) warnings.Add("incomplete");
        if (source.Uses.Any(u => u.Asset == original && u.Kind == "host" && !u.Verified)) warnings.Add("unverified_use");
        return new(relationship, changes.ToArray(), consumers.Take(64).ToArray(), uses.Take(64).ToArray(),
            warnings.Order().ToArray());
    }
}
