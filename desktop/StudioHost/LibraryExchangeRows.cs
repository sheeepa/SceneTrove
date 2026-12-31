using System.Security.Cryptography;
using System.Text;
using SceneTrove.Adapters.Models;
using SceneTrove.Adapters.Storage;
using SceneTrove.Modules.Preview.Domain;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Modules.Search.Domain;
using SceneTrove.UseCases;

namespace SceneTrove.StudioHost;

internal sealed partial class LibraryExchangeSearch
{
    static void Validate(string[] ids, LibraryQuery q, bool current, int limit)
    {
        if (q?.Text == null || q.Text.Length > 512 || q.Text.Any(char.IsControl) ||
            q.Mode is not ("name" or "fast" or "deep") || q.MaxHeightMm is <= 0 || q.MaxWidthMm is <= 0 ||
            q.FileFormat is {} format && (format.Length is 0 or >16 || !format.All(char.IsAsciiLetterOrDigit)) ||
            q.MainColor is {} color && (color.Length is 0 or >24 || !color.All(char.IsAsciiLetter)) ||
            q.Kind is not (null or "image" or "model" or "staticMesh" or "blueprint") ||
            q.Mode == "name" && (q.Without != null || q.ReferencePng != null) ||
            q.Mode != "name" && (Encoding.UTF8.GetByteCount(q.Text) > 512 ||
                string.IsNullOrWhiteSpace(q.Text) && q.ReferencePng == null) ||
            q.ReferencePng is { Length: 0 or > 8388608 } ||
            q.Without is { } negative && (string.IsNullOrWhiteSpace(negative) ||
                negative.Any(char.IsControl) || Encoding.UTF8.GetByteCount(negative) > 512) ||
            limit is < 1 or > 60 || ids == null || ids.Length > 8 || !current && ids.Length == 0 ||
            ids.Any(string.IsNullOrWhiteSpace) || ids.Distinct().Count() != ids.Length)
            throw new ReadFailure("invalid_input");
    }

    sealed class SearchRows(LibraryQuery query, LocalSources sources)
    {
        readonly NameFilter filter = new(query.Mode == "name" ? query.Text : "", query.Kind, query.MaxHeightMm,
            false, query.ExcludeParts);
        readonly Dictionary<string, (LibraryHit Hit, LinkedRoot Root, StoredAsset File)> visible = new(StringComparer.Ordinal);
        readonly List<SearchPartition> partitions = [];
        int unknown;

        public void Add(Inventory view, string label, IVectorReader? reader,
            IReadOnlyDictionary<string,QueryFact> facts,CancellationToken ct)
        {
            string id = view.Stamp.LibraryId;
            var packs = view.Packs.Where(p => !p.Hidden).ToDictionary(p => p.Id);
            var selected = packs.Values.Select(p => p.SourceId).ToHashSet();
            var roots = view.Roots.Where(r => selected.Contains(r.Id)).ToDictionary(r => r.Id);
            if (roots.Count != selected.Count || roots.Values.Any(r => !sources.Current(r)))
                throw new ReadFailure("not_available");
            var attributes=new CatalogAttributes(view,facts,sources.Unchanged,packs.Keys.ToArray());
            var verified=new Dictionary<string,bool>();
            var eligible = new List<CatalogItem>();
            foreach (var asset in view.Assets)
            {
                ct.ThrowIfCancellationRequested();
                if (!asset.Entry || !packs.TryGetValue(asset.PackId, out var pack)) continue;
                if (!roots.TryGetValue(asset.SourceId, out var root) || pack.SourceId != root.Id ||
                    !ArchiveFiles.Key(asset.File.Key) || asset.Name == null || asset.Name.Any(char.IsControl))
                    throw new ReadFailure("invalid_library");
                var decision = filter.Match(asset.Name, asset.File.Key, asset.Kind, asset.Form, asset.HeightMm);
                if (decision is not (Visibility.Included or Visibility.Unknown))continue;
                var values=attributes.Get(asset,verified);
                if (values.WidthMm>query.MaxWidthMm || query.FileFormat!=null && values.Format!=null &&
                    !query.FileFormat.Equals(values.Format,StringComparison.OrdinalIgnoreCase) ||
                    query.MainColor!=null && values.MainColor!=null &&
                    !query.MainColor.Equals(values.MainColor,StringComparison.OrdinalIgnoreCase))continue;
                if (decision==Visibility.Unknown || query.MaxWidthMm!=null && values.WidthMm==null ||
                    query.FileFormat!=null && values.Format==null || query.MainColor!=null && values.MainColor==null)
                {
                    unknown++;
                    continue;
                }
                if (!sources.Unchanged(root, asset.File)) throw new ReadFailure("stale_snapshot");
                var hit = new LibraryHit(asset.Reference(id), label, pack.Name, asset.Name, asset.Kind,
                    asset.HeightMm, asset.File.Key,WidthMm:values.WidthMm,FileFormat:values.Format,MainColor:values.MainColor);
                if (!visible.TryAdd(id + "/" + asset.Id, (hit, root, asset))) throw new ReadFailure("invalid_library");
                if (visible.Count > 250000) throw new ReadFailure("over_budget");
                if (query.Mode != "name")
                    eligible.Add(new(asset.Id, asset.SourceId, hit.Asset.Revision, asset.Name, asset.Kind, asset.Form,
                        asset.HeightMm, asset.Components));
            }
            if (query.Mode != "name") partitions.Add(new(view.Stamp, eligible.ToArray(), reader));
        }

        public void Previews(ManagedSession owner, List<ArchiveFiles.ClosedLibrary> holds, Access[] selected,
            LibraryHit[] page, CancellationToken ct)
        {
            foreach (var group in page.GroupBy(hit => hit.Asset.LibraryId, StringComparer.Ordinal))
            {
                var members = group.ToDictionary(r => r.Asset.AssetId, r => visible[group.Key + "/" + r.Asset.AssetId].File);
                var previews = new Dictionary<string, byte[]>();
                void AddPreview(StoredAsset asset, byte[] data)
                {
                    ct.ThrowIfCancellationRequested();
                    if (PreviewBudget.Validate(data, false) != null ||
                        asset.Thumbnail != Convert.ToHexString(SHA256.HashData(data))) return;
                    try { previews[asset.Id] = owner.SmallPreview(data); }
                    catch (ReadFailure e) when (e.Code is "invalid_preview" or "preview_too_large") { }
                }
                if (owner.LibraryId == group.Key)
                {
                    foreach (var asset in members.Values)
                        if (asset.Thumbnail != null) AddPreview(asset, owner.Catalog.Thumbnail(asset.Thumbnail));
                }
                else
                {
                    var guard = holds.Single(h => h.Id == group.Key);
                    var access = selected.Single(s => s.Id == guard.Id);
                    SecondLibrary.Thumbnails(guard.FileName, guard.Id, access.Packs, members.Values.ToArray(), AddPreview, ct);
                }
                for (int i = 0; i < page.Length; i++)
                    if (page[i].Asset.LibraryId == group.Key && previews.TryGetValue(page[i].Asset.AssetId, out var data))
                        page[i] = page[i] with { Thumbnail = data };
            }
        }

        sealed record LocationKey(string File,string Parent,string Sha,long Bytes,long Modified,long Changed,
            string RelativeKey,string Kind,string Form,string? Reader,string? Fallback);

        LocationKey Location(LibraryHit hit)
        {
            string key=hit.Asset.LibraryId+"/"+hit.Asset.AssetId;
            var file=visible[key].File;
            var source=file.File;
            // Exact same verified file in the same physical directory. No inference from a name,
            // rendered thumbnail, similarity, or even equal bytes at two independent locations.
            bool verified=source.Identity.Length>0 && source.DirectoryIdentity.Length>0 && source.Sha256.Length==64 &&
                file.State is not ("pending" or "budget" or "blockedReference");
            return new(source.Identity,source.DirectoryIdentity,source.Sha256,source.Bytes,source.Modified,source.Changes,
                source.Key,file.Kind,file.Form,file.Signature,verified?null:key);
        }

        LibraryHit[] Group(LibraryHit[] rows,string current)
        {
            if(!query.FoldCopies)return rows;
            return rows.GroupBy(Location).Select(g=>
            {
                // Keep the first authorized hit's order. Prefer local origin only on an exact tie.
                var chosen=query.Mode=="name"?g.FirstOrDefault(r=>r.Asset.LibraryId==current)??g.First():g.First();
                return chosen with {Copies=g.Count()};
            }).ToArray();
        }

        public async Task<(LibraryResults Result, RankingResult? Ranking)> PageAsync(ModelCenter models,
            CatalogStamp current, int offset, int limit, RankingResult? cached, CancellationToken ct)
        {
            if (query.Mode == "name")
            {
                var all = visible.Values.Select(v => v.Hit).OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(r => r.Asset.LibraryId, StringComparer.Ordinal).ThenBy(r => r.Asset.AssetId, StringComparer.Ordinal)
                    .ToArray();
                var grouped=Group(all,current.LibraryId);
                var page=grouped.Skip(offset).Take(limit).ToArray();
                return (new(page,null,false,false,grouped.Length,unknown,all.Length),null);
            }
            byte[]? image = null;
            if (cached == null && query.ReferencePng != null)
            {
                try { image = ManagedSearch.NormalizeImage(query.ReferencePng); }
                catch (CoreError) { throw new ReadFailure("invalid_input"); }
            }
            var scope=partitions.OrderBy(p=>p.Stamp.LibraryId,StringComparer.Ordinal).ToArray();
            if(cached!=null)await models.ValidateAcrossAsync(current,scope,cached.Generation,ct);
            var ranking=cached??await models.AcrossAsync(current,scope,
                new(query.Text,query.Without,query.Mode=="deep",null,image,200),ct);
            var raw = ranking.Items.Select(r =>
            {
                if (!visible.TryGetValue(r.Item.AssetId, out var row) || row.Hit.Asset.Revision != r.Item.Revision ||
                    !sources.Current(row.Root) || !sources.Unchanged(row.Root, row.File.File))
                    throw new ReadFailure("stale_snapshot");
                return row.Hit with {Group=r.Group, View=r.View, Rank=r.Rank};
            }).ToArray();
            var shown=Group(raw,current.LibraryId);
            return (new(shown.Skip(offset).Take(limit).ToArray(),null,ranking.Partial,ranking.Refined,
                shown.Length,unknown,raw.Length),ranking);
        }
    }
}
