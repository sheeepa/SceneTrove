using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;
using SceneTrove.Modules.Relations.Domain;

namespace SceneTrove.Modules.Relations.Application;

// Derive edges only from the permitted catalog snapshot. A missing record is not proof that an
// external file is absent when an exclusion, parser limitation or mount conflict can explain it.
public static class CatalogLinks
{
    public static RelationFact[] Project(string library, CatalogRelation[] rows,
        IReadOnlyDictionary<string, string> rootNames, Func<string, string, bool> permitted, CancellationToken ct)
    {
        var output = new List<RelationFact>(rows.Length);
        foreach (var group in rows.GroupBy(r => r.Item.SourceId))
        {
            ct.ThrowIfCancellationRequested();
            if (!rootNames.TryGetValue(group.Key, out var rootName)) continue;
            var allowed = group.Where(r => permitted(group.Key, r.Item.File.Key)).ToArray();
            var current = allowed.Where(r => r.Current).ToDictionary(r => r.Item.File.Key, StringComparer.Ordinal);
            var visibleNames = current.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var owners = new Dictionary<string, DependencyFact[]>(StringComparer.Ordinal);
            var partial = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in current.Values)
            {
                ct.ThrowIfCancellationRequested();
                if (item.Observation == null) continue;
                foreach (var dependencyGroup in item.Observation.References.GroupBy(r => r.OwnerKey ?? item.Item.File.Key))
                {
                    var owner = dependencyGroup.Key;
                    if (!current.ContainsKey(owner) || owner != item.Item.File.Key &&
                        (RelationKeys.Extension(owner) != "mtl" || !item.Observation.References.Any(r =>
                            r.Role == "material" && r.Key == owner && r.Available &&
                            RelationKeys.Same(r.Sha256, current[owner].Item.File.Sha256))))
                    {
                        partial.Add(item.Item.File.Key);
                        continue;
                    }
                    var values = new List<DependencyFact>();
                    foreach (var reference in dependencyGroup)
                    {
                        if (!permitted(group.Key, reference.Key))
                        {
                            partial.Add(owner);
                            continue;
                        }
                        current.TryGetValue(reference.Key, out var target);
                        bool resolved = reference.Available && target != null &&
                            RelationKeys.Same(reference.Sha256, target.Item.File.Sha256) &&
                            reference.Bytes == target.Item.File.Bytes;
                        string state = resolved ? "resolved" : !reference.Available && target == null ? "missing" : "unverified";
                        values.Add(new(reference.Role, reference.Key, target?.Item.Reference(library), state, reference.Sha256));
                    }
                    if (owners.TryGetValue(owner, out var existing) && !values.SequenceEqual(existing))
                        partial.Add(owner);
                    else owners[owner] = values.ToArray();
                }
            }

            var plugins = current.Keys.Where(k => RelationKeys.Extension(k) == "uplugin")
                .GroupBy(k => k.Contains('/') ? k[..k.LastIndexOf('/')] : "", StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count() == 1 ? RelationKeys.Leaf(g.Single())[..^8] : "",
                    StringComparer.OrdinalIgnoreCase);
            var mounts = current.Values.Where(r => r.Observation?.Unreal != null).ToDictionary(r => r.Item.Id,
                r => PhysicalPackage.Resolve(r.Item.File.Key, rootName, r.Observation!.Unreal!.Raw, plugins));
            var known = current.Values.Where(r => mounts.GetValueOrDefault(r.Item.Id) != null)
                .ToLookup(r => mounts[r.Item.Id]!, new MountComparer());
            foreach (var row in allowed)
            {
                ct.ThrowIfCancellationRequested();
                var item = row.Item;
                var observation = row.Observation;
                bool omitted = partial.Contains(item.File.Key);
                var mount = row.Current ? mounts.GetValueOrDefault(item.Id) : null;
                var links = row.Current ? owners.GetValueOrDefault(item.File.Key) ?? [] : [];
                if (observation?.Unreal is { } ue && row.Current)
                {
                    var list = new List<DependencyFact>();
                    foreach (var (path, role) in ue.Hard.Select(p => (p, "hard")).Concat(ue.Soft.Select(p => (p, "soft"))))
                    {
                        var key = mount?.PhysicalKey(path) ?? "";
                        if (key.Length == 0) { list.Add(new(role, path, null, "unverified")); continue; }
                        if (!permitted(group.Key, key + ".uasset") || !permitted(group.Key, key + ".umap"))
                        { omitted = true; continue; }
                        var matches = known[new(mount!.Prefix, path)].Take(2).ToArray();
                        if (matches.Length == 1)
                            list.Add(new(role, path, matches[0].Item.Reference(library), "resolved", matches[0].Item.File.Sha256));
                        else list.Add(new(role, path, null, matches.Length > 1 ? "ambiguous" :
                            visibleNames.Contains(key + ".uasset") || visibleNames.Contains(key + ".umap")
                                ? "unverified" : "missing"));
                    }
                    links = list.ToArray();
                }
                else if (!row.Current && observation != null)
                {
                    // Keep historical dependency evidence for revision comparisons without granting reads of old paths.
                    links = observation.References.Where(d => permitted(group.Key, d.Key))
                        .Select(d => new DependencyFact(d.Role, d.Key, null,
                            d.Available ? "resolved" : "unverified", d.Sha256)).ToArray();
                    omitted |= links.Length != observation.References.Length;
                }
                // A model's complete observed input list includes the maps referenced by its MTL.
                // Keep it for comparisons without drawing extra direct edges from OBJ to texture.
                DependencyFact[]? inputs = null;
                if (observation is { Unreal: null, References.Length: > 0 })
                {
                    inputs = observation.References.Where(d => permitted(group.Key, d.Key) &&
                        permitted(group.Key, d.OwnerKey ?? item.File.Key)).Select(d =>
                    {
                        bool known = d.Available && (!row.Current || current.TryGetValue(d.Key, out var file) &&
                            RelationKeys.Same(d.Sha256, file.Item.File.Sha256) && d.Bytes == file.Item.File.Bytes);
                        return new DependencyFact(d.Role, d.Key, null, known ? "resolved" : "unverified", d.Sha256);
                    }).ToArray();
                    omitted |= inputs.Length != observation.References.Length;
                }
                string[]? names = observation?.Parts.Where(p => p.Role == "material").Select(p => p.Label).ToArray();
                int? count = observation?.Slots is uint slots && slots <= int.MaxValue ? (int)slots : null;
                if (names?.Length != count) names = null;
                output.Add(new(item.Reference(library), item.SourceId, item.PackId, item.File.Key, item.Name, item.Kind,
                    observation?.Format ?? RelationKeys.Extension(item.File.Key), item.File.Sha256, item.File.Bytes, links,
                    observation?.XyzMm.ElementAtOrDefault(0), observation?.XyzMm.ElementAtOrDefault(1),
                    item.HeightMm, count, names, CanCopy: row.Current && row.CanCopy, Current: row.Current,
                    Truncated: omitted || item.State is "pending" or "blockedReference" or "budget",
                    Mount: mount == null ? null : group.Key + "/" + mount.Prefix, PreviewHash: item.Thumbnail, ObservedInputs: inputs, PackageKey: mount?.Name));
            }
        }
        return output.ToArray();
    }

    private sealed class MountComparer : IEqualityComparer<PhysicalPackage>
    {
        public bool Equals(PhysicalPackage? x, PhysicalPackage? y) => x != null && y != null &&
            x.Prefix == y.Prefix && x.Name.Equals(y.Name, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode(PhysicalPackage value) =>
            HashCode.Combine(value.Prefix, StringComparer.OrdinalIgnoreCase.GetHashCode(value.Name));
    }
}
