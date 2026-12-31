using SceneTrove.Adapters;
using SceneTrove.Adapters.Formats;
using SceneTrove.Adapters.Models;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Client;
using SceneTrove.Contracts;
using SceneTrove.Host;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Application;
using SceneTrove.Modules.Library.Application;
using SceneTrove.Modules.Metadata.Application;
using SceneTrove.Modules.Models.Application;
using SceneTrove.Modules.Preview.Application;
using SceneTrove.Modules.Search.Application;
using SceneTrove.Modules.Selection.Application;
using SceneTrove.UseCases;

namespace SceneTrove.StudioHost;

// The composition root owns exactly one library. No work runs after its resources are retired.
public sealed class ManagedSession : IAsyncDisposable
{
    readonly LibraryOwner owner;
    readonly RootChanges changes=new();
    readonly ScanService scans;
    readonly ManagedSearch search;
    readonly ModelCenter models;
    readonly IndexSchedule schedule;
    readonly NativeReads catalog;
    readonly LibraryScope scope;
    readonly DocumentStore documents;
    readonly SelectionStore selections;
    readonly FormatInspector inspector;
    readonly LocalSources sources=new();
    readonly CatalogStore inventory;
    readonly IPreviewEncoder encoder;
    readonly ReadServices services;
    bool closed;
    internal Modules.Library.Contracts.LinkedRoot[] BoundRoots() => scope.BoundRoots();
    internal Modules.Library.Contracts.LinkedRoot[] AllRoots() => new RootStore(owner.Database).Roots();
    internal Modules.Catalog.Contracts.IFormatInspector ArchiveInspector => inspector;
    internal CatalogStore Catalog => inventory;
    internal DocumentStore Documents => documents;
    internal SelectionStore Selections => selections;
    internal LibraryBackup Backups { get; }
    internal ApplicationBasket? SharedBasket {get; private set;}
    public IBrowse Browser { get; }
    public WorkspacePorts Ports { get; }
    public IWorkspaceReads Reads => search;
    public string LibraryId => owner.Id;
    public string Home => owner.Home;
    internal string? ApplicationHome {get;private init;}
    internal WindowsLayout? Layout {get;}
    public IModelCenter Models => models;
    internal ModelCenter QueryCenter => models;
    internal byte[] SmallPreview(byte[] png) => encoder.Encode(png, 128, 128 * 1024);
    public IBackgroundJobs Jobs => schedule;
    public IRelationshipAccess Relations { get; }
    public IModelViewer Viewer { get; }
    public ITextureAccess Textures { get; }
    public IOrganization Organization { get; }
    public IPrimaryPacks Products {get;}
    public IMetadataExchange Sheets {get;}
    internal PresetService Quality {get;}
    readonly ProjectDelivery projects;
    public IProjectDelivery Projects=>projects;
    internal Modules.Library.Contracts.ICopyJournal CopyRecords { get; }
    public IFileTransfer Transfer { get; }
    public ILibraryExchange Exchange { get; }
    public IAssetRights Rights { get; }
    public AccessManager Access { get; private set; } = null!;

    ManagedSession(LibraryOwner owner,FormatInspector inspector,IPreviewEncoder encoder,Func<byte[][],byte[]> contact,
        string? sceneDigest,WindowsLayout? layout)
    {
        Layout=layout;
        this.owner=owner;
        this.encoder=encoder;
        this.inspector=inspector;
        var db=owner.Database;
        var roots=new RootStore(db);
        inventory=new CatalogStore(db);
        scope=new LibraryScope(db,roots,inventory,sources);
        selections=new SelectionStore(db);
        documents=new DocumentStore(db);
        var backup=Backups=new LibraryBackup(owner.Home,db);
        var policy=new SourcePolicy(sources,owner.Home);
        var materials=string.IsNullOrEmpty(sceneDigest)?null:new MaterialReader(
            Path.Combine(AppContext.BaseDirectory,"SceneTrove.SceneWorker.exe"),sceneDigest);
        var inspection=new Inspection(new StaticInspection(inspector,materials),sources,inventory,sources);
        scans=new ScanService(scope,sources,inventory,inspection);
        var library=new SourceService(scope,roots,inventory,sources,policy,changes,scans,backup);
        var browser=new CatalogQueries(scope,roots,inventory,selections,documents);
        Browser=browser;
        var packs=new PackService(scope,roots,inventory,selections,browser,scans,changes,sources,contact);
        var selection=new SelectionService(scope,roots,selections);
        catalog=new NativeReads(browser,packs,browser,null,library);
        // Keep older libraries bound to their existing component store. New installs and caches
        // live outside App, partitioned by library. Consent and index ownership stay in the library.
        string? runtime=layout==null || Directory.Exists(Path.Combine(Home,"Components")) ||
            Directory.Exists(Path.Combine(Home,"ModelsV1","Weights"))?null:layout.Models;
        string components=runtime==null?Home:Path.Combine(runtime,LibraryId);
        var modelKit=new LocalModelKit(Home,LibraryId,new ComponentStore(components),managedLibrary:true,
            runtime,layout?.Cache);
        var modelService=new ModelService(modelKit);
        var vectors=new VectorSearch(modelService,new SqliteVectorStore(Home,LibraryId,new CatalogIndex(db)),new PicturePolicy());
        var covers=new ModelCovers(db);
        Viewer=new ModelViewer(scope,inventory,covers,inspector,sources,materials);
        var inputs=new SearchPictures(scope,inventory,covers,Viewer);
        string? ConfirmedTerms(CatalogStamp stamp, AssetReference reference, CancellationToken ct)
        {
            var note=documents.SearchTerms(stamp,ct).GetValueOrDefault(reference);
            if(note==null)return null;
            // Only the item's own accepted fields. Package inheritance may have a different
            // input grant at query time. Personal notes and unaccepted suggestions stay out.
            return string.Join(" ",note.Tags.Concat(note.Aliases).Append(note.Category)
                .Where(s=>!string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));
        }
        models=new ModelCenter(modelService,vectors,catalog,catalog,catalog,inputs,
            (reference,token)=>documents.TitleAsync(scope.Current(token).Stamp,reference,token),inputs.AnglesAsync,ConfirmedTerms);
        var journal=new JobJournal(db);
        journal.Recover();
        schedule=new IndexSchedule(journal,catalog,models,()=>
            roots.Roots().All(r=>!r.Linked || !r.Online || r.Phase=="complete") &&
            inventory.Snapshot().Assets.All(a=>a.State!="pending") && inventory.Snapshot().Assets.Any(a=>a.Entry));
        packs.AdvanceJobs=schedule.Pump;
        var relationSource=new RelationSource(scope,inventory,documents,selections,sources,Home);
        var relations=new RelationService(catalog,relationSource,
            new Modules.Relations.Application.RelationEngine(),new Adapters.Relations.ManagedRepairs(Home),inspector,TimeProvider.System);
        Relations=relations;
        projects=new ProjectDelivery(this,scope,new ProjectInputs(this,scope,relationSource));
        var exchange=new LibraryExchange(this);
        Exchange=exchange;
        services=new ReadServices(catalog,catalog,models,catalog,encoder,TimeProvider.System)
            {Backup=backup.ApprovedAsync,Inputs=scope.InputsAllowed,References=relations,BindMove=exchange.BindMove,
                BindProject=projects.Bind,HostHistory=projects.Usage,ModelJobs=schedule,NormalizeReference=ManagedSearch.NormalizeImage,
                MatchedPicture=(item,view,ct)=>inputs.MatchedAsync(new(item.AssetId,item.SourceId,item.Revision,
                    item.Name,item.Kind,item.HeightMm,[view],item.Form),ct)};
        search=new ManagedSearch(models,new WorkspaceReads(catalog,LibraryId,services.DesktopPreview),catalog,catalog,browser,inputs.MatchedAsync);
        var extras=new UsageService(scope,documents,selections);
        Rights=extras;
        Textures=new Adapters.Textures.TextureAccess(ReadImageAsync,CheckImageAsync,inspector.Pixels);
        var products=new PrimaryPacks(scope,documents);
        Products=products;
        var organization=new OrganizationService(services.Desktop,catalog,catalog,documents,documents,new MetadataRules(),
            new CollectionRules(),new ConditionPolicy(),TimeProvider.System,extras,products);
        Organization=organization;
        var sheets=new MetadataExchange(this,scope,organization);
        Sheets=sheets;
        services.AttachSheets(sheets.Bind,sheets.Build);
        services.AttachOperations(new(organization,documents,Rights,(asset,ct)=>
        {
            var current=scope.Browsable(ct);
            var item=current.Assets.SingleOrDefault(a=>a.Reference(LibraryId)==asset) ??
                throw new ReadFailure("not_available");
            if (current.Roots.Single(r=>r.Id==item.SourceId).Online) scope.CheckEvidence(current,item);
            scope.Verify(current.Stamp,ct);
        },relations,(person,range,grant)=>new PrimaryPacks(scope,documents,person,range,grant)));
        Quality=new PresetService(scope,new PresetStore(db),inventory,NumericChecks.Create());
        Ports=new(library,packs,backup,selection,search,search,search,search,Quality);
        CopyRecords=new CopyJournal(db);
        Transfer=new FileTransfer(this, CopyRecords, sources, policy, changes, ArchiveFiles.Space);
    }

    public static async Task<ManagedSession> OpenAsync(LibraryChoice choice,string workerPath,string expectedSha256,
        IPreviewEncoder encoder,Func<byte[][],byte[]> contact,CancellationToken ct,string? applicationHome=null,string? sceneDigest=null,
        Func<Task<bool>>? approveUpgrade=null,WindowsLayout? layout=null)
    {
        if(layout!=null)
        {
            if(layout.Account!=applicationHome)throw new ReadFailure("invalid_layout");
            var files=new LocalSources();
            if(new[]{layout.Program,layout.Models,layout.Cache,layout.Account}.Any(p=>files.Overlaps(p,choice.Folder)))
                throw new ReadFailure("overlap");
        }
        ct.ThrowIfCancellationRequested();
        var owner=new LibraryOwner(choice);
        ManagedSession? session=null;
        try
        {
            if(owner.Database.RequiresUpgrade)
            {
                if(approveUpgrade==null || !await approveUpgrade())throw new ReadFailure("upgrade_declined");
                ct.ThrowIfCancellationRequested();
                var db=owner.Database;
                var before=db.Stamp;
                var prior=await new DocumentStore(db).ReadMetadataAsync(before,ct);
                new MetadataRules().Validate(prior,before.LibraryId);
                await using var guard=new LibraryBackup(owner.Home,db);
                string operation=Guid.NewGuid().ToString("N");
                await guard.ApprovedAsync(operation,before,ct);
                var verified=LibraryBackup.Verify(guard.SnapshotFolder(operation),ct);
                if(verified.Owner!=before.LibraryId || verified.Operation!=operation || verified.Snapshot==null)
                    throw new ReadFailure("invalid_backup");
                db.UpgradeMetadata(before,operation,verified.Snapshot,ct);
            }
            if(!string.IsNullOrEmpty(sceneDigest) && (!string.Equals(sceneDigest,expectedSha256,StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(workerPath,Path.Combine(AppContext.BaseDirectory,"SceneTrove.SceneWorker.exe"),StringComparison.OrdinalIgnoreCase)))
                throw new ReadFailure("unverified_worker");
            session=new ManagedSession(owner,new FormatInspector(workerPath,expectedSha256),encoder,contact,sceneDigest,layout)
                {ApplicationHome=applicationHome};
            await session.InitializeAsync(ct);
            return session;
        }
        catch
        {
            if (session!=null) await session.DisposeAsync();
            else owner.Dispose();
            throw;
        }
    }

    Task CheckImageAsync(AssetReference reference,CancellationToken ct)
    {
        var file=scope.Resolve(reference.AssetId,ct);
        if (file.Reference(LibraryId)!=reference || !Modules.Catalog.Domain.CatalogPaths.Image(
            Modules.Catalog.Domain.CatalogPaths.Extension(file.File.Key)) ||
            !sources.Unchanged(scope.Root(file.SourceId),file.File)) throw new ReadFailure("stale_snapshot");
        return Task.CompletedTask;
    }

    async Task<byte[]> ReadImageAsync(AssetReference reference,int maximum,CancellationToken ct)
    {
        await CheckImageAsync(reference,ct);
        var file=scope.Resolve(reference.AssetId,ct);
        return await sources.ReadAsync(scope.Root(file.SourceId),file.File,maximum,ct);
    }

    Task InitializeAsync(CancellationToken ct)
    {
        scope.PollPresence();
        if(ApplicationHome!=null)
        {
            var selection=(SelectionService)Ports.Selection;
            try { SharedBasket=new ApplicationBasket(this,scope,new RootStore(owner.Database),ApplicationHome); }
            catch(Exception e) when(e is ReadFailure or IOException or UnauthorizedAccessException)
            {
                // Keep source files and library-specific decisions available. Never create a second local basket.
                selection.BasketReady=false;
            }
            if(SharedBasket!=null)
            {
                selection.Shared=SharedBasket;
                services.Operations!.AttachBaskets(SharedBasket);
            }
        }
        foreach(var root in scope.Current(ct).Roots.Where(r=>r.Watch))
        {
            changes.Watch(root);
            changes.Dirty(root.Id);
        }
        Access = new AccessManager(services, Home);
        Backups.Start();
        return Task.CompletedTask;
    }

    public static Task<LibraryChoice> RestoreAsync(string backup,string parent,CancellationToken ct) =>
        LibraryBackup.RestoreAsync(backup,parent,ct);

    public async ValueTask DisposeAsync()
    {
        if (closed) return;
        closed=true;
        try
        {
            if (Access!=null) await Access.DisposeAsync();
            await projects.CloseAsync();
            if(Viewer is IAsyncDisposable viewport) await viewport.DisposeAsync();
            await schedule.DisposeAsync();
            await search.DisposeAsync();
            await models.DisposeAsync();
        }
        finally
        {
            try { await Backups.DisposeAsync(); }
            finally
            {
                try { SharedBasket?.Dispose(); }
                finally { changes.Dispose(); scans.Dispose(); owner.Dispose(); }
            }
        }
    }
}
