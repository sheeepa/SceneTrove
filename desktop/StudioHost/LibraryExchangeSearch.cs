using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Search.Domain;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Adapters.Models;
using static SceneTrove.StudioHost.LibraryExchange;

namespace SceneTrove.StudioHost;

// Secondary handles live for one operation only. Approval does not open a second application session.
internal sealed partial class LibraryExchangeSearch(ManagedSession session)
{
    sealed record Access(string Path, string Id, string Name, string Seal, string[] Packs, long Until);
    sealed record Cursor(string Query, int Offset, long Until, RankingResult? Ranking);
    readonly Lock sync = new();
    readonly Dictionary<string, Access> offers = [], grants = [];
    readonly Dictionary<string, Cursor> pages = [];
    readonly LocalSources sources = new();

    static string Label(string path) => Directory.GetParent(path)?.Name ?? "Library";
    static string Seal(ArchiveFiles.ClosedLibrary lease, ReadOnlyInventory value) =>
        $"{lease.Stamp}/{value.LibraryId}/{value.Scope}/{value.Catalog}/{value.Sequence}";

    static void Check(ArchiveFiles.ClosedLibrary lease, ReadOnlyInventory inventory, Access access)
    {
        lease.Check();
        if (access.Until <= Environment.TickCount64 || lease.Id != access.Id || Seal(lease, inventory) != access.Seal)
            throw new ReadFailure("stale_snapshot");
    }

    public Task<LibraryOffer> InspectAsync(string folder, CancellationToken ct) => Task.Run(() =>
    {
        string path = FileIdentity.Plain(folder);
        if (path.Equals(session.Home, FileIdentity.Compare)) throw new ReadFailure("same_library");
        using var lease = new ArchiveFiles.ClosedLibrary(path);
        if (lease.Id == session.LibraryId) throw new ReadFailure("same_library");
        var view = SecondLibrary.Read(lease.FileName, lease.Id, [], ct);
        var roots = view.Roots.ToDictionary(r => r.Id);
        var items = view.Packs.Select(p => new LibraryPackOption(p.Id, p.Name, roots[p.SourceId].Path)).ToArray();
        if (items.Any(p => !MigrateRoots.Local(p.Source) || p.Name.Any(char.IsControl)))
            throw new ReadFailure("invalid_library");
        lease.Check();
        var offer = new LibraryOffer(Token(), lease.Id, Label(path), items);
        lock (sync)
        {
            if (offers.Count >= 8) offers.Remove(offers.MinBy(p => p.Value.Until).Key);
            offers.Add(offer.Ticket, new(path, lease.Id, offer.DisplayName, Seal(lease, view),
                items.Select(p => p.Id).ToArray(), Expires));
        }
        return offer;
    }, ct);

    public Task<LibraryGrant> ApproveAsync(string ticket, string[] packIds, CancellationToken ct)
    {
        if (packIds is not { Length: >= 1 and <= 128 } || packIds.Distinct().Count() != packIds.Length)
            throw new ReadFailure("invalid_input");
        var requested = packIds.ToArray();
        return Task.Run(() =>
        {
            Access offer;
            lock (sync)
            {
                if (!offers.TryGetValue(ticket, out var selected) || !requested.All(selected.Packs.Contains) ||
                    selected.Until <= Environment.TickCount64) throw new ReadFailure("not_available");
                offer = selected;
            }
            using var lease = new ArchiveFiles.ClosedLibrary(offer.Path);
            var inventory = SecondLibrary.Read(lease.FileName, offer.Id, [], ct);
            Check(lease, inventory, offer);
            var grant = new LibraryGrant(Token(), offer.Id, offer.Name, requested.Length);
            ct.ThrowIfCancellationRequested();
            lock (sync)
            {
                if (!offers.Remove(ticket)) throw new ReadFailure("not_available");
                foreach (string id in grants.Where(p => p.Value.Until <= Environment.TickCount64 || p.Value.Id == offer.Id)
                    .Select(p => p.Key).ToArray()) grants.Remove(id);
                if (grants.Count >= 8) throw new ReadFailure("over_budget");
                grants.Add(grant.Id, offer with { Packs = requested, Until = Environment.TickCount64 + 1800000 });
            }
            return grant;
        }, ct);
    }

    public Task RecheckAsync(string id,CancellationToken ct)=>Task.Run(()=>
    {
        Access access;
        lock(sync)access=grants.GetValueOrDefault(id)??throw new ReadFailure("not_available");
        using var lease=new ArchiveFiles.ClosedLibrary(access.Path);
        Check(lease,SecondLibrary.Read(lease.FileName,access.Id,[],ct),access);
        lock(sync)if(grants.GetValueOrDefault(id)!=access)throw new ReadFailure("not_available");
    },ct);

    public void Revoke(string id)
    {
        lock (sync)
        {
            grants.Remove(id);
            offers.Remove(id);
            pages.Clear();
        }
    }

    public Task<LibraryResults> FindAsync(string[] grantIds, LibraryQuery query, bool includeCurrent, string? cursor,
        int limit, CancellationToken ct)
    {
        Validate(grantIds, query, includeCurrent, limit);
        string[] requested = grantIds.Order(StringComparer.Ordinal).ToArray();
        var input = query with { ReferencePng = query.ReferencePng?.ToArray() };
        return Task.Run(async () =>
        {
            var current = session.Catalog.Snapshot();
            var stamp = includeCurrent ? current.Stamp : (CatalogStamp?)null;
            var key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { requested, query = input with { ReferencePng = null }, includeCurrent, stamp,
                    image = input.ReferencePng is { } bytes ? SHA256.HashData(bytes) : null })));
            Access[] selected;
            Cursor? page = null;
            lock (sync)
            {
                selected = requested.Select(k => grants.TryGetValue(k, out var grant) &&
                    grant.Until > Environment.TickCount64 ? grant : throw new ReadFailure("not_available")).ToArray();
                if (cursor != null && (!pages.TryGetValue(cursor, out page) || page.Query != key ||
                    page.Until <= Environment.TickCount64)) throw new ReadFailure("stale_snapshot");
            }
            var rows = new SearchRows(input, sources);
            var holds = new List<ArchiveFiles.ClosedLibrary>();
            var readers = new List<IVectorReader>();
            try
            {
                if (includeCurrent) rows.Add(current, Label(session.Home), null,
                    session.Catalog.QueryFacts(current.Stamp,ct),ct);
                foreach (var access in selected)
                {
                    ct.ThrowIfCancellationRequested();
                    var guard = new ArchiveFiles.ClosedLibrary(access.Path);
                    holds.Add(guard);
                    var data = SecondLibrary.Read(guard.FileName, access.Id, access.Packs, ct);
                    Check(guard, data, access);
                    var packs = data.Packs.Where(p => access.Packs.Contains(p.Id)).ToArray();
                    var identity = new CatalogStamp(access.Id, access.Seal, data.Scope.ToString(), data.Catalog.ToString());
                    IVectorReader? reader = null;
                    if (input.Mode != "name")
                    {
                        var published=SecondLibrary.Published(guard.FileName,access.Id,access.Packs,ct);
                        reader = SqliteVectorStore.OpenSecondary(access.Path, access.Id, ct, published);
                        readers.Add(reader);
                    }
                    rows.Add(new(identity, data.Roots, packs, data.Assets), access.Name, reader,
                        SecondLibrary.Attributes(guard.FileName,access.Id,access.Packs,ct),ct);
                }
                CheckGrants();
                int offset = page?.Offset ?? 0;
                var (result, ranking) = await rows.PageAsync(session.QueryCenter, current.Stamp, offset, limit, page?.Ranking, ct);
                CheckGrants();
                if (input.Thumbnails) rows.Previews(session, holds, selected, result.Items, ct);
                if (page != null && page.Until<=Environment.TickCount64) throw new ReadFailure("stale_snapshot");
                foreach (var guard in holds) guard.Check();
                if (session.Catalog.Snapshot().Stamp != current.Stamp) throw new ReadFailure("stale_snapshot");
                lock (sync)
                {
                    CheckGrants();
                    if (offset + result.Items.Length >= result.Total) return result;
                    string Remember(int start)
                    {
                        if (pages.Count >= 64) pages.Remove(pages.MinBy(p => p.Value.Until).Key);
                        var next=Token();
                        pages.Add(next,new(key,start,page?.Until??Expires,ranking));
                        return next;
                    }
                    return result with { Cursor=Remember(offset+result.Items.Length),
                        FirstCursor=page==null && ranking!=null ? Remember(0) : null };
                }
            }
            finally
            {
                foreach (var db in readers) db.Dispose();
                foreach (var file in holds) file.Dispose();
            }

            void CheckGrants()
            {
                ct.ThrowIfCancellationRequested();
                lock (sync)
                    if (requested.Any(k => !grants.TryGetValue(k, out var grant) || grant.Until <= Environment.TickCount64))
                        throw new ReadFailure("not_available");
            }
        }, ct);
    }
}
