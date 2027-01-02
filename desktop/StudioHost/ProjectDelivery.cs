using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Application;
using SceneTrove.Modules.Delivery.Contracts;

namespace SceneTrove.StudioHost;

// Offline simulation is separate from explicit, desktop-confirmed file exchange.
// No client provides a path, host command or credential.
internal sealed partial class ProjectDelivery(ManagedSession owner,LibraryScope scope,ProjectInputs inputs) : IProjectDelivery,IHostExchange
{
    sealed record Review(string Id,ProjectTarget Target,ProjectScope Inputs,AssetReference[] Picks,bool Whole,
        string Digest,DeliveryReview Result,string? Client,long Until);
    readonly object sync=new();
    readonly SemaphoreSlim prepare=new(1,1);
    readonly Dictionary<string,ProjectTarget> targets=[];
    readonly Dictionary<string,Review> offers=[];
    readonly Dictionary<string,ProjectProof> finished=[];
    readonly ProjectDecisions policy=new();
    bool closed;
    static string Token()=>Guid.NewGuid().ToString("N");
    static string Digest<T>(T data)=>Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));
    static ReadFailure Unavailable()=>new("not_available");
    static ReadFailure Stale()=>new("stale_snapshot");
    static string UserText(string value,int max=64)
    {
        if(string.IsNullOrWhiteSpace(value) || value.Length>max || value.Any(ch=>char.IsControl(ch) ||
            ch is '*' or '"' or '?' or '|' or '/' or '\\' or ':' or '<' or '>') ||
            value.Trim()!=value || value.EndsWith('.'))throw new ReadFailure("invalid_input");
        return value.Normalize();
    }

    internal static TargetDescription Describe(ProjectTarget target)=>new(target.Project,target.Session,
        target.Host,target.Version,target.Name,target.Destination,target.Preset,target.Simulated,target.Compatible,
        [..target.Mounts],[..target.Plugins]);

    public TargetDescription[] Targets()
    {
        lock(sync)return targets.Values.Select(Describe).ToArray();
    }

    public TargetDescription Connect(ProjectChoice project)
    {
        if(project.Host is not ("ue" or "blender") || project.Plugins?.Length>16 ||
           !Version.TryParse(project.Version,out var version) || version.Minor<0 || project.Version.Length>18)
            throw new ReadFailure("invalid_input");
        var destination=string.Join("/",project.Destination.Split('/').Select(x=>UserText(x)));
        if(destination.Length>160)throw new ReadFailure("invalid_input");
        var plugins=(project.Plugins??[]).Select(x=>UserText(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        bool ue=project.Host=="ue";
        if(!ue && plugins.Length!=0)throw new ReadFailure("invalid_input");
        string[] formats=["fbx","obj","gltf","glb","png","jpeg","jpg","tga","exr","hdr"];
        var target=new ProjectTarget(Token(),Token(),project.Host,project.Version,UserText(project.Label),destination,
            UserText(project.Preset),ue?["Game",..plugins]:[],plugins,formats,
            ue?version.Major==5:version.Major==4,true,1);
        lock(sync)
        {
            if(closed || targets.Count>=16)throw Unavailable();
            Ledger.Register(target);
            targets.Add(target.Session,target);
        }
        return Describe(target);
    }

    public void Disconnect(string session)
    {
        lock(sync)
        {
            if(!targets.Remove(session))throw Unavailable();
            foreach(var id in offers.Where(x=>x.Value.Target.Session==session).Select(p=>p.Key).ToArray())
            {
                offers.Remove(id);
                approved.Remove(id);
                finished.Remove(id);
            }
        }
    }

    public async Task CloseAsync()
    {
        lock(sync){closed=true;StopWatching();connections.Clear();hostOffers.Clear();offers.Clear();targets.Clear();finished.Clear();undos.Clear();approved.Clear();}
        await prepare.WaitAsync();
        try {storage?.Dispose();}
        finally {prepare.Release();}
    }

    ProjectTarget Current(string session)
    {
        lock(sync)return !closed && targets.TryGetValue(session,out var target)?target:throw Unavailable();
    }

    static ProjectPreview Display(Review plan)
    {
        var result=plan.Result;
        return new(plan.Id,Describe(plan.Target),plan.Digest,result.Parts.Select(p=>new PreflightLine(
            p.Source.Item,p.Source.Name,p.Source.Format,p.Action,p.Mapping,[..p.Blockers],[..p.Warnings],
            p.Source.Purpose=="object",p.Source.Bytes,p.Source.Needs.Length,p.Source.Slots,[..p.Source.Dimensions])).ToArray(),
            result.Created,result.Reused,result.Blocked,result.NewBytes,[..result.Warnings],plan.Whole);
    }

    public Task<ProjectPreview> PreviewAsync(string session,AssetReference[] selection,bool wholePack,CancellationToken ct,
        string? client=null)
    {
        var picks=selection.ToArray();
        if(picks.Any(x=>x.LibraryId!=owner.LibraryId))throw Unavailable();
        return Task.Run(async()=>
        {
            await prepare.WaitAsync(ct);
            try
            {
                var active=Current(session);
                var state=Ledger.Read(active.Project);
                var target=active with {Generation=state.Target.Generation};
                var source=await inputs.ReadAsync(picks,wholePack,ct);
                var result=policy.Review(target,source.Inputs,state.Objects,ct);
                string digest=Digest(new {source,result,wholePack});
                var ticket=Token();
                var plan=new Review(ticket,target,source,picks,wholePack,digest,result,client,Environment.TickCount64+300000);
                scope.Verify(source.Stamp,ct);
                lock(sync)
                {
                    if(Current(session)!=active)throw Stale();
                    foreach(var key in offers.Where(p=>p.Value.Until<Environment.TickCount64).Select(p=>p.Key).ToArray())
                    {
                        offers.Remove(key);
                        approved.Remove(key);
                        finished.Remove(key);
                    }
                    if(offers.Count>=16)throw new ReadFailure("busy");
                    offers.Add(ticket,plan);
                }
                return Display(plan);
            }
            finally {prepare.Release();}
        },ct);
    }

    Review Pending(string id)
    {
        lock(sync)
        {
            if(!offers.TryGetValue(id,out var plan) || plan.Until<=Environment.TickCount64 ||
                Current(plan.Target.Session).Project!=plan.Target.Project)throw Stale();
            return plan;
        }
    }

    public string Describe(string ticket)
    {
        var plan=Pending(ticket);
        scope.Verify(plan.Inputs.Stamp,default);
        var display=Display(plan);
        return JsonSerializer.Serialize(new {format=1,mode="offline-preview",operation=plan.Id,executed=false,
            plan.Digest,display.Target,display.Files,display.NewFiles,display.Reused,display.Blocked,display.Bytes},
            new JsonSerializerOptions {WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
    }

    internal ApprovedProject Bind(string code,string ticket,CatalogStamp stamp,IReadOnlySet<PackKey> allowed)
    {
        if(BindHost(code,ticket,stamp,allowed) is {} handoff)return handoff;
        var plan=Pending(ticket);
        if(string.IsNullOrEmpty(code) || plan.Client!=code || plan.Inputs.Stamp!=stamp ||
            !plan.Inputs.Packs.All(allowed.Contains))throw Unavailable();
        lock(sync)
        {
            if(approved.Remove(ticket))
                return new(ticket,async ct=>
                {
                    var r=await RunAsync(ticket,code,ct);
                    return new ProjectProof(ticket,r.State,r.Added,r.Reused,r.Retained,r.Pending,true);
                },true);
        }
        return new(ticket,ct=>RecordAsync(ticket,code,ct));
    }

    public Task<ProjectProof> RecordAsync(string ticket,CancellationToken ct)=>RecordAsync(ticket,null,ct);

    Task<ProjectProof> RecordAsync(string ticket,string? client,CancellationToken ct)=>Task.Run(async()=>
    {
        await prepare.WaitAsync(ct);
        try
        {
            var plan=Pending(ticket);
            if(plan.Client!=client)throw Unavailable();
            scope.Verify(plan.Inputs.Stamp,ct);
            var current=await inputs.ReadAsync(plan.Picks,plan.Whole,ct);
            if(Digest(current)!=Digest(plan.Inputs) || Ledger.Read(plan.Target.Project).Target.Generation!=plan.Target.Generation)
                throw Stale();
            lock(sync)if(finished.TryGetValue(ticket,out var prior))return prior;
            ct.ThrowIfCancellationRequested();
            var result=plan.Result;
            var receipt=new ProjectProof(ticket,"planned",0,0,result.Blocked,0,true);
            lock(sync)
            {
                if(Pending(ticket)!=plan)throw Stale();
                scope.Verify(current.Stamp,ct);
                finished.Add(ticket,receipt);
                return receipt;
            }
        }
        finally {prepare.Release();}
    },ct);
}
