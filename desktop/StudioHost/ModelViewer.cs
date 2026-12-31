using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Formats;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Adapters.Storage;
using SceneTrove.Adapters.Textures;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Preview.Domain;

namespace SceneTrove.StudioHost;

internal sealed class ModelViewer(LibraryScope scope,CatalogStore catalog,ModelCovers covers,
    IViewportReader reader,LocalSources disk,MaterialReader? materials) : IModelViewer,IAsyncDisposable
{
    // One service per open library. The cache only contains live window leases.
    // No client token is the owner of a shared computation.
    sealed record Content(StaticMesh Mesh,MaterialView? Material);
    sealed record Key(AssetReference Asset,string Instance,string Scope,string Input);
    sealed class Work(Func<CancellationToken,Task<Content>> load)
    {
        public readonly CancellationTokenSource Stop=new();
        public Task<Content> Result {get;private set;}=null!;
        public int Users;
        public void Start()=>Result=Task.Run(()=>load(Stop.Token));
        public async Task EndAsync()
        {
            await Stop.CancelAsync().ConfigureAwait(false);
            try {await Result.ConfigureAwait(false);}
            catch (Exception) { /* Each subscriber observes its own failure. */ }
            finally {Stop.Dispose();}
        }
    }
    readonly Lock gate=new();
    readonly Dictionary<Key,Work> active=[];
    bool closed;

    Work Acquire(Key key,Func<CancellationToken,Task<Content>> load)
    {
        lock(gate)
        {
            if(closed) throw new ReadFailure("not_available");
            if(!active.TryGetValue(key,out var work))
            {
                if(active.Count>=4)throw new ReadFailure("busy");
                work=new Work(load);
                active.Add(key,work);
                work.Start();
            }
            work.Users++;
            return work;
        }
    }

    Task ReleaseAsync(Key key,Work work)
    {
        lock(gate)
        {
            if(--work.Users!=0 || !active.Remove(key))return Task.CompletedTask;
        }
        return work.EndAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Work[] pending;
        lock(gate)
        {
            closed=true;
            pending=active.Values.ToArray();
            active.Clear();
        }
        await Task.WhenAll(pending.Select(w=>w.EndAsync())).ConfigureAwait(false);
    }

    async Task<Content> LoadAsync(LinkedRoot root,StoredAsset asset,Dictionary<string,SourceFile> grant,
        FormatObservation facts,CancellationToken ct)
    {
        await using var inputs=disk.For(root,grant);
        var primary=await inputs.FindAsync(asset.File.Key,ct)??throw new ReadFailure("not_available");
        MaterialView? surface=null;
        byte[] bytes;
        if(facts.Reader=="clay.4" || facts.Format is "glTF" or "GLB" && facts.Reader!="compatibility")
        {
            if(materials==null)throw new ReadFailure("unverified_worker");
            surface=await materials.ReadAsync(primary,inputs,facts.References,checked((int)(facts.Triangles??0)),
                checked((int)(facts.Slots??0)),ct);
            bytes=MaterialReader.InspectionMesh(surface,ct);
        }
        else
        {
            var reply=await reader.ReadMeshAsync(primary,inputs,ct);
            if (!facts.References.SequenceEqual(reply.Dependencies)) throw new ReadFailure("stale_snapshot");
            bytes=reply.Scene;
        }
        var mesh=new StaticMesh(bytes,ct);
        if (mesh.Triangles!=facts.Triangles || mesh.Slots!=facts.Slots && !(facts.Slots==0 && mesh.Slots==1)) throw new ReadFailure("stale_snapshot");
        inputs.Check();
        return new(mesh,surface);
    }
    public Task<IModelDocument> OpenAsync(AssetReference reference,CancellationToken ct)=>Task.Run<IModelDocument>(async()=>
    {
        var view=scope.Current(ct);
        var asset=view.Assets.SingleOrDefault(a=>a.Reference(view.Stamp.LibraryId)==reference)
            ??throw new ReadFailure("not_available");
        var facts=catalog.Facts(asset);
        if(asset.Kind!="model" || asset.State=="pending" || facts?.Triangles==null || facts.Status is not ("ready" or "implicitScene"))
            throw new ReadFailure("unsupported_file");
        if(facts.References.Any(d=>!d.Available)) throw new ReadFailure("incomplete_dependencies");
        scope.CheckEvidence(view,asset);
        var entries=view.Assets.Where(a=>a.SourceId==asset.SourceId).ToDictionary(a=>a.File.Key,a=>a.File,StringComparer.Ordinal);
        var grant=facts.References.Select(d=>d.Key).Append(asset.File.Key).Distinct()
            .ToDictionary(key=>key,key=>entries[key],StringComparer.Ordinal);
        var root=view.Roots.Single(r=>r.Id==asset.SourceId);
        var signature=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            {asset.Signature,root.Identity,files=grant.Values.OrderBy(f=>f.Key,StringComparer.Ordinal)});
        var key=new Key(reference,view.Stamp.InstanceId,view.Stamp.ScopeEpoch,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(signature)));
        var work=Acquire(key,token=>LoadAsync(root,asset,grant,facts,token));
        try
        {
            var content=await work.Result.WaitAsync(ct).ConfigureAwait(false);
            var mesh=content.Mesh;
            var labels=facts.Parts.Where(p=>p.Role=="material").Select(p=>p.Label).ToArray();
            var summary=new MeshSummary(asset.Name,facts.Format,facts.Unit,facts.Basis,facts.XyzMm.ToArray(),facts.Raw?.ToArray(),
                mesh.Triangles,mesh.Positions,Enumerable.Range(0,mesh.Slots)
                    .Select(i=>labels.ElementAtOrDefault(i) is {Length:>0} name?name:"#"+(i+1)).ToArray(),
                facts.References.Where(r=>r.Role is not ("material" or "buffer")).Select(r=>r.Role+" · "+r.Key)
                    .Distinct().ToArray(),mesh.HasUv,mesh.Maps,covers.Changed(reference,asset.Thumbnail),
                content.Material?.Evidence?.Reader??(content.Material==null?"compatibility":"sharp-gltf"),
                content.Material?.Evidence?.GeneratedNormals==true);
            var current=scope.Current(ct);
            if(current.Stamp!=view.Stamp && !catalog.CanContinue(view.Stamp,current.Stamp))
                throw new ReadFailure("stale_snapshot");
            scope.CheckEvidence(current,asset);
            lock(gate) if(closed) throw new ReadFailure("not_available");
            return new Document(scope,covers,current.Stamp,reference,summary,content,asset.Thumbnail,()=>ReleaseAsync(key,work));
        }
        catch {await ReleaseAsync(key,work);throw;}
    },ct);

    sealed class Document(LibraryScope scope,ModelCovers covers,CatalogStamp expected,AssetReference item,
        MeshSummary summary,Content content,string? thumbnail,Func<Task> release) : IModelDocument,IViewedSurface
    {
        readonly SemaphoreSlim access=new(1,1);
        readonly CancellationTokenSource lifetime=new();
        CatalogStamp stamp=expected;
        StaticMesh? mesh=content.Mesh;
        MaterialView? material=content.Material;
        Func<Task>? releaseWork=release;
        string? expectedCover=thumbnail;
        public MeshSummary Summary {get;private set;}=summary;

        StoredAsset Validate(CancellationToken ct)
        {
            var view=scope.Current(ct);
            if (view.Stamp.InstanceId!=stamp.InstanceId || view.Stamp.LibraryId!=stamp.LibraryId ||
                view.Stamp.ScopeEpoch!=stamp.ScopeEpoch || mesh==null) throw new ReadFailure("stale_snapshot");
            var file=view.Assets.SingleOrDefault(a=>a.Reference(stamp.LibraryId)==item)??throw new ReadFailure("not_available");
            scope.CheckEvidence(view,file);
            if(file.Thumbnail!=expectedCover) throw new ReadFailure("stale_snapshot");
            stamp=view.Stamp;
            return file;
        }

        static InspectionPass.Camera Pose(CameraPose camera)=>new(camera.Orbit,camera.Tilt,camera.Scale,camera.PanX,
            camera.PanY,(InspectionPass.Pass)camera.Mode,(InspectionPass.Rig)camera.Light,camera.Slot);

        public async Task ValidateAsync(CancellationToken ct)
        {
            await access.WaitAsync(ct).ConfigureAwait(false);
            try { await Task.Run(()=>Validate(ct),ct).ConfigureAwait(false); }
            finally {access.Release();}
        }

        public async Task<RenderedView> RenderAsync(CameraPose camera,int width,int height,CancellationToken ct)
        {
            using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);
            var token=cancel.Token;
            await access.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return await Task.Run(()=>
                {
                    Validate(token);
                    var result=InspectionPass.Render(mesh!,Pose(camera),width,height,token);
                    Validate(token);
                    return new RenderedView(width,height,result.Bgra,result.Visible);
                },token).ConfigureAwait(false);
            }
            finally {access.Release();}
        }

        public async Task<MaterialView?> AcquireAsync(CancellationToken ct)
        {
            await ValidateAsync(ct);
            return material;
        }

        public Task SaveCaptureAsync(int[] squareBgra,CancellationToken ct)
        {
            if(material==null || squareBgra.Length!=640*640 || squareBgra.Distinct().Take(3).Count()<3)
                throw new ReadFailure("no_preview");
            return SaveAsync(null,(int[])squareBgra.Clone(),ct);
        }

        public Task SetCoverAsync(CameraPose? camera,CancellationToken ct)=>SaveAsync(camera,null,ct);
        async Task SaveAsync(CameraPose? camera,int[]? capture,CancellationToken ct)
        {
            using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);
            var token=cancel.Token;
            await access.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await Task.Run(()=>
                {
                    Validate(token);
                    byte[]? png=capture==null?null:ModelArtwork.Encode(capture,640);
                    if (camera!=null)
                    {
                        var result=InspectionPass.Render(mesh!,Pose(camera),640,640,token);
                        if(result.Visible<20) throw new ReadFailure("no_preview");
                        png=ModelArtwork.Encode(result.Bgra,640);
                    }
                    var asset=Validate(token);
                    token.ThrowIfCancellationRequested();
                    stamp=covers.Set(stamp,asset,png);
                    expectedCover=scope.Resolve(item.AssetId,token).Thumbnail;
                    Summary=Summary with {HasCustomCover=png!=null};
                },token).ConfigureAwait(false);
            }
            finally {access.Release();}
        }

        public async ValueTask DisposeAsync()
        {
            await lifetime.CancelAsync().ConfigureAwait(false);
            await access.WaitAsync().ConfigureAwait(false);
            Func<Task>? done;
            try {mesh=null;material=null;done=releaseWork;releaseWork=null;}
            finally {access.Release();}
            if(done!=null) await done().ConfigureAwait(false);
        }
    }
}
