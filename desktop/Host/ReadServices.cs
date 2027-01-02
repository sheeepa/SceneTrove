using SceneTrove.Adapters;
using SceneTrove.ApplicationContracts;
using SceneTrove.Client;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Application;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Preview.Application;
using SceneTrove.Modules.Preview.Contracts;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.UseCases;

namespace SceneTrove.Host;

public sealed class ReadServices(ILibraryVersion versions, ICatalogReader catalog, ISearchReader search,
    IThumbnailSource images, IPreviewEncoder encoder, TimeProvider clock)
{
    public static StudioAccess BindStudio(StudioGrant grants,StudioServices services)=>
        new StudioExecutor(services).Bind(grants);

    public Func<string,CatalogStamp,CancellationToken,Task>? Backup { get; init; }
    public Func<string,string,CatalogStamp,IReadOnlySet<PackKey>,ApprovedSheet>? BindSheet {get;private set;}
    public Func<string,string,CatalogStamp,IReadOnlySet<PackKey>,ApprovedProject>? BindProject {get;init;}
    AppBuildInfo? build;
    public void AttachSheets(Func<string,string,CatalogStamp,IReadOnlySet<PackKey>,ApprovedSheet> bind,AppBuildInfo info)
    {
        if(BindSheet!=null)throw new InvalidOperationException();
        BindSheet=bind;
        build=info;
    }
    public Func<string,string,CatalogStamp,ApprovedMove>? BindMove {get;init;}
    public Func<CatalogItem,string,CancellationToken,Task<byte[]>>? MatchedPicture {get;init;}
    public Func<byte[],byte[]>? NormalizeReference {get;init;}
    public IndexSchedule? ModelJobs {get;init;}
    public Func<AssetReference,CatalogStamp,HostEvidence[]>? HostHistory {get;init;}
    public IReferenceReview? References { get; init; }
    public InputAccess? Inputs { get; init; }
    internal TimeProvider Clock => clock;
    public ApprovedOrganization? Operations { get; private set; }
    public void AttachOperations(ApprovedOrganization operations)
    {
        if (Operations!=null) throw new InvalidOperationException();
        Operations=operations;
    }
    ReadScope DesktopScope => new(null, new HashSet<PackKey>(), true, default, DateTimeOffset.MaxValue, clock);
    public ReadSnapshot Desktop => new(versions, catalog, DesktopScope);
    public IPreviewQuery DesktopPreview => new PreviewQuery(Desktop, images, new PicturePolicy(), encoder);

    internal AuthorizedReads Authorize(CatalogStamp stamp, IReadOnlySet<PackKey> selected, ClientApproval approval,
        CancellationToken token, DateTimeOffset expiry,string code)
    {
        var scope = new ReadScope(stamp, selected, approval.Previews, token, expiry, clock);
        if(approval.Comparison is {} comparison)
        {
            if(comparison.Client!=code || comparison.Library!=stamp.LibraryId)throw new ReadFailure("not_available");
            token.Register(comparison.Revoke);
        }
        var snapshot = new ReadSnapshot(versions, catalog, scope,Inputs);
        // One explicit desktop approval is valid for one local snapshot. Retries re-verify the same operation.
        var operation=Guid.NewGuid().ToString("N");
        async Task RunBackup(CatalogStamp actual,CancellationToken ct)
        {
            scope.Check(actual);
            if (!approval.Backup || Backup==null || stamp!=actual) throw new ReadFailure("not_available");
            await Backup(operation,actual,ct);
            scope.Check(actual);
        }
        ApprovedMove? move=null;
        if(approval.MoveTicket is {} ticket)
        {
            var bound=BindMove?.Invoke(code,ticket,stamp)??throw new ReadFailure("not_available");
            move=new(ticket,async ct=>
            {
                scope.Check(stamp);
                await bound.Execute(ct);
                scope.Check(stamp);
            });
        }
        var project=approval.ProjectTicket is {} projectKey?
            BindProject?.Invoke(code,projectKey,stamp,selected)??throw new ReadFailure("not_available"):null;
        var sheet=approval.SheetTicket is {} key?
            BindSheet?.Invoke(code,key,stamp,selected)??throw new ReadFailure("not_available"):null;
        return new(snapshot, scope, catalog, search,
            new PreviewQuery(snapshot, images, new PicturePolicy(), encoder,approval.Previews?MatchedPicture:null), clock,
            Operations?.Bind(snapshot,scope,approval),approval.Backup ? RunBackup : null,References,move,sheet,build,project,HostHistory,approval.DeepReview,
            approval.ModelJobs?ModelJobs:null,approval.ReferenceImage,approval.Comparison,approval.Review==null ? null :
                new WorkspaceRequests(approval.Review,code,clock,token,approval.Automatic),approval.Studio);
    }

}
