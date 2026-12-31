using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

public sealed class LibraryExchange(ManagedSession session) : ILibraryExchange,ISharedBasket,ILibraryMove,IComparisonAccess
{
    readonly LibraryExchangeSearch search = new(session);
    readonly LibraryExchangeArchives archives = new(session);
    readonly MigrationWriter move=new(session);
    readonly LibraryExchangeLinks links = new(session);

    public async Task<ComparisonReview> ReviewAsync(string folder,string client,CancellationToken ct)
    {
        if(string.IsNullOrEmpty(client))throw new ReadFailure("invalid_input");
        // Each connection gets independent secondary leases, cursor keys and revocation.
        var reader=new LibraryExchangeSearch(session);
        var offer=await reader.InspectAsync(folder,ct);
        return new(offer,async (ids,token)=>
        {
            var grant=await reader.ApproveAsync(offer.Ticket,ids,token);
            return new(client,session.LibraryId,(query,cursor,limit,cancellation)=>
                reader.FindAsync([grant.Id],query,true,cursor,limit,cancellation),
                cancellation=>reader.RecheckAsync(grant.Id,cancellation),()=>reader.Revoke(grant.Id));
        });
    }

    public Task<BasketView> BasketAsync(string[] grants,CancellationToken ct)=>
        search.BasketAsync(grants,ct);

    public Task<BasketResultView> ApplyBasketAsync(string[] grants,BasketCommand command,string operation,CancellationToken ct)=>
        search.ApplyBasketAsync(grants,command,operation,ct);

    public Task<LibraryOffer> InspectAsync(string folder, CancellationToken ct) => search.InspectAsync(folder, ct);
    public Task<LibraryGrant> ApproveAsync(string ticket, string[] packIds, CancellationToken ct) =>
        search.ApproveAsync(ticket, packIds, ct);
    public void Revoke(string grantId) => search.Revoke(grantId);
    public Task<LibraryResults> SearchAsync(string[] grantIds, string query, bool includeCurrent,
        string? cursor, int limit, CancellationToken ct) =>
        FindAsync(grantIds, new(query), includeCurrent, cursor, limit, ct);
    public Task<LibraryResults> FindAsync(string[] grantIds, LibraryQuery query, bool includeCurrent,
        string? cursor, int limit, CancellationToken ct) =>
        search.FindAsync(grantIds, query, includeCurrent, cursor, limit, ct);

    public Task<MovePlan> PreviewMoveAsync(AssetReference[] assets,string parent,CancellationToken ct,string? clientCode=null)=>
        move.PreviewAsync(assets,parent,ct,clientCode);
    internal ApprovedMove BindMove(string code,string ticket,CatalogStamp stamp)=>move.Bind(code,ticket,stamp);
    public Task<ArchiveReceipt> CreateMoveAsync(string ticket,CancellationToken ct)=>move.PublishAsync(ticket,ct);

    public Task<ArchivePlan> PreviewArchiveAsync(AssetReference[] assets, string parent, CancellationToken ct) =>
        archives.PreviewArchiveAsync(assets, parent, ct);
    public Task<ArchivePlan> PreviewRestoreAsync(string archive, string parent, CancellationToken ct) =>
        archives.PreviewRestoreAsync(archive, parent, ct);
    public Task<ArchiveReceipt> PublishAsync(string ticket, CancellationToken ct) => archives.PublishAsync(ticket, ct);

    public Task<LinkReview> PreviewLinkAsync(string sourceId, bool restore, CancellationToken ct) =>
        links.PreviewAsync(sourceId, restore, ct);
    public Task ChangeLinkAsync(string ticket, CancellationToken ct) => links.ChangeAsync(ticket, ct);

    internal static string Token() => Guid.NewGuid().ToString("N");
    internal static long Expires => Environment.TickCount64 + 300000;
}
