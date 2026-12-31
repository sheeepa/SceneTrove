using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

// The desktop selects a local directory or report. Clients receive opaque offers only.
// A receipt records a historical, user-reviewed observation, never authorization to modify a project.
internal sealed partial class ProjectDelivery
{
    sealed record Offer(HostOffer Preview,string? Client,ProjectScope Scope,long Expires,
        Func<CancellationToken,Task<ProjectProof>> Execute,ApprovedOriginal? File=null);
    readonly Dictionary<string,Offer> hostOffers=[];
    sealed record Item(string Key,string Object,string Owner,string Action,AssetReference Source,
        string Sha256,JsonElement Facts,string Format);
    sealed record Observation(int Version,string Project,string Operation,string Host,[property:JsonPropertyName("host_version")]string HostVersion,
        string Manifest,string Saved,Item[] Items,[property:JsonPropertyName("verified_utc")]long VerifiedUtc,string Event);
    static readonly JsonSerializerOptions Wire=new()
    {
        PropertyNameCaseInsensitive=true,MaxDepth=12,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };

    HostOffer Remember(HostOffer preview,string? client,ProjectScope scopeData,Func<CancellationToken,Task<ProjectProof>> action,
        ApprovedOriginal? file=null)
    {
        lock(sync)
        {
            foreach(var key in hostOffers.Keys.Where(k=>hostOffers[k].Expires<=Environment.TickCount64).ToArray())
            {
                hostOffers.Remove(key);
                finished.Remove(key);
            }
            if(closed || hostOffers.Count>=16)throw new ReadFailure("busy");
            hostOffers.Add(preview.Ticket,new(preview,client,scopeData,LibraryExchange.Expires,action,file));
            return preview;
        }
    }

    ApprovedProject? BindHost(string client,string ticket,CatalogStamp stamp,IReadOnlySet<PackKey> allowed)
    {
        lock(sync)
        {
            if(!hostOffers.TryGetValue(ticket,out var offer))return null;
            if(closed || offer.Client!=client || string.IsNullOrEmpty(client) || offer.Scope.Stamp!=stamp ||
                offer.Expires<=Environment.TickCount64 || !offer.Scope.Packs.All(allowed.Contains))throw Unavailable();
            if(offer.File!=null)return new(ticket,_=>throw Unavailable(),Original:offer.File);
            return new(ticket,ct=>ConfirmHostAsync(ticket,client,ct),HostAction:offer.Preview.Action);
        }
    }

    bool IsNativeSelection(AssetReference[] selection)
    {
        var assets=owner.Catalog.Snapshot().Assets;
        return selection.Length>0 && selection.All(p=>assets.Any(a=>a.Reference(owner.LibraryId)==p &&
            a.Entry && a.File.Key.EndsWith(".uasset",StringComparison.OrdinalIgnoreCase)));
    }

    public Task<ProjectProof> ConfirmAsync(string ticket,CancellationToken ct)=>ConfirmHostAsync(ticket,null,ct);
    async Task<ProjectProof> ConfirmHostAsync(string ticket,string? client,CancellationToken ct)
    {
        await prepare.WaitAsync(ct);
        try
        {
            Offer plan;
            lock(sync)
            {
                if(closed || !hostOffers.TryGetValue(ticket,out plan!) || plan.Client!=client ||
                    plan.Expires<=Environment.TickCount64)throw Unavailable();
            }
            bool native=plan.Preview.Action is "send" or "receipt" && plan.Scope.Inputs.All(f=>f.Format=="uasset");
            var current=await inputs.ReadAsync(plan.Scope.Selected,false,ct,native);
            if(native)NativeSet.Prepare(owner,current,false);
            if(Digest(current)!=Digest(plan.Scope))throw Stale();
            ct.ThrowIfCancellationRequested();
            lock(sync)
            {
                if(closed || !hostOffers.ContainsKey(ticket))throw Unavailable();
            }
            // Publication verifies the output on replay. Recording uses unique per-object keys.
            return await plan.Execute(ct);
        }
        finally {prepare.Release();}
    }

    async Task<ProjectScope> HostInputs(AssetReference[] selected,CancellationToken ct)
    {
        var source=await inputs.ReadAsync(selected.ToArray(),false,ct);
        bool fbx=source.Inputs.Any(i=>i.Format=="fbx");
        if(fbx && (source.Inputs.Length!=2 || source.Inputs.Count(i=>i.Format=="fbx")!=1 || source.Inputs.Count(i=>i.Format=="png")!=1 ||
                source.Inputs.Select(i=>Path.GetFileNameWithoutExtension(i.SourceKey))
                    .Distinct(StringComparer.OrdinalIgnoreCase).Count()!=2 ||
                source.Inputs.Any(i=>i.SourceKey.Count(c=>c=='/')!=1 ||
                    Path.GetFileNameWithoutExtension(i.SourceKey) is not {Length:>0 and <=58} name ||
                    !name.All(c=>char.IsAsciiLetterOrDigit(c) || c=='_'))))
            throw new ReadFailure("unsupported_file");
        if(source.Inputs.Length is 0 or >32 || source.Inputs.Sum(i=>i.Bytes)>128L<<20 ||
            source.Inputs.Any(i=>i.Blockers.Length!=0 || i.Bytes>64L<<20 || i.Purpose!="object" ||
                i.Format is not ("glb" or "png" or "fbx") || i.Needs.Length!=0 || i.Permission.Length!=64))
            throw new ReadFailure("unsupported_file");
        if(fbx)
        {
            string Name(string format)=>Path.GetFileNameWithoutExtension(source.Inputs.Single(i=>i.Format==format).SourceKey);
            if(Name("png").Equals("M_"+Name("fbx"),StringComparison.OrdinalIgnoreCase))
                throw new ReadFailure("unsupported_file");
        }
        return source;
    }

    public async Task<HostOffer> PrepareExportAsync(AssetReference[] selected,string parent,bool dependencies,
        string? client,CancellationToken ct)
    {
        var source=await inputs.ReadAsync(selected.ToArray(),false,ct);
        var files=source.Inputs.Where(i=>dependencies || source.Selected.Contains(i.Item)).ToArray();
        if(files.Any(i=>i.Permission.Length!=64 || i.Blockers.Contains("copy_not_approved")))
            throw new ReadFailure("copy_not_approved");
        var plan=await owner.Transfer.ExportAsync(source.Selected,dependencies,parent,null,ct);
        if(plan.Ticket==null || plan.Problems.Length!=0 || plan.Files.Length!=files.Length ||
            plan.Files.Any(f=>f.NeedsRights!=null))throw Unavailable();
        var preview=new HostOffer(plan.Ticket,dependencies?"export_bundle":"export_originals",plan.Target,
            plan.Files.Select(f=>f.Key).ToArray(),plan.Bytes);
        return Remember(preview,client,source,async token=>
        {
            var result=await owner.Transfer.CommitAsync(plan.Ticket,token);
            if(result.Operation!=plan.Ticket || result.Directory!=plan.Target || result.Files!=plan.Files.Length ||
                result.Bytes!=plan.Bytes || result.SourceId!=null)throw Stale();
            return new(plan.Ticket,"export_verified",result.Files,0,0,0,false);
        });
    }

    public async Task<HostOffer> PrepareFilesAsync(AssetReference[] selected,string parent,string? client,CancellationToken ct)
    {
        var source=await HostInputs(selected,ct);
        return await PrepareFilesCoreAsync(source,parent,client,ct);
    }

    async Task<HostOffer> PrepareFilesCoreAsync(ProjectScope source,string parent,string? client,CancellationToken ct,
        SessionBinding? binding=null,Action? check=null,NativeSet? native=null)
    {
        var archive=new LibraryExchangeArchives(owner);
        var plan=await archive.PreviewArchiveAsync(source.Selected,parent,ct,binding,check,native);
        if(plan.Ticket==null || plan.Problems.Length!=0 || !plan.Files.All(f=>(f.Selected || native!=null) && f.Allowed))throw Unavailable();
        var preview=new HostOffer(plan.Ticket,binding==null?"archive":"send",plan.Destination,
            native==null?plan.Files.Select(f=>f.RelativePath).ToArray():native.Entries.Select(m=>
                m.Mount+" · "+m.Class+" · "+string.Join(", ",m.Modules)).ToArray(),plan.Bytes);
        return Remember(preview,client,source,async token=>
        {
            check?.Invoke();
            var actual=await archive.PublishAsync(plan.Ticket,token);
            using var output=new ArchiveFiles.Folder(actual.Directory);
            var document=ArchivePreflight.Read(output,token);
            if(document.Binding!=binding || Digest(new {document.Native})!=Digest(new {Native=native}) ||
                actual.ManifestSha256!=ArchivePreflight.Hash(ArchivePreflight.Encode(document)) ||
                !document.Files.Where(i=>i.Selected).Select(i=>i.Asset).ToHashSet().SetEquals(source.Selected) ||
                !document.Files.Select(i=>i.Asset).ToHashSet().SetEquals(source.Inputs.Select(i=>i.Item)))throw Stale();
            owner.Catalog.IssuedArchive(source.Stamp,document.Id,actual.ManifestSha256,native==null?source.Selected:source.Inputs.Select(i=>i.Item).ToArray(),
                binding?.Endpoint.Host,binding?.Endpoint.Project);
            check?.Invoke();
            return new(plan.Ticket,binding==null?"files_ready":"awaiting_host",actual.Files,0,0,0,false);
        });
    }

    async Task<(Observation Data,string Target)> ReadObservation(string path,ProjectScope source,CancellationToken ct)
    {
        var report=new FileInfo(FileIdentity.Plain(path,true));
        if(source.Inputs.Any(i=>i.Format=="fbx"))return await ReadEngineAsync(report,source,ct);
        if(report.Name!="reopened.json" || report.Directory?.Parent?.Parent is not {} parent ||
            !report.Directory.Parent.Name.EndsWith(".blend.scenetrove",StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParseExact(report.Directory.Name,"N",out _))throw Unavailable();
        using var folder=new ArchiveFiles.Folder(report.Directory.FullName);
        var bytes=folder.Small(report.Name,1<<20);
        Observation doc;
        try {doc=JsonSerializer.Deserialize<Observation>(bytes,Wire)??throw Unavailable();}
        catch(JsonException){throw Unavailable();}
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if(doc.Version!=1 || doc.Event!="reopened" || doc.Host!="blender" ||
            doc.Operation!=report.Directory.Name || doc.Items.Length is <1 or >32 ||
            doc.Items.Any(i=>i==null) || doc.VerifiedUtc is <1 || doc.VerifiedUtc>now+60 ||
            doc.HostVersion.Length is <1 or >48 || !doc.HostVersion.All(c=>char.IsAsciiLetterOrDigit(c) || c is '.' or ' ') ||
            doc.Manifest.Length!=64 || !doc.Manifest.All(char.IsAsciiHexDigit))throw Unavailable();
        string name=report.Directory.Parent.Name[..^8];
        using var location=new ArchiveFiles.Folder(parent.FullName);
        string target=Path.Combine(parent.FullName,name);
        if(doc.Project!=ArchivePreflight.Hash(Encoding.UTF8.GetBytes(target.ToLowerInvariant())))throw Stale();
        await using var file=location.Open(name);
        if(file.Length is <=0 or >536870912 ||
            Convert.ToHexStringLower(await SHA256.HashDataAsync(file,ct))!=doc.Saved)throw Stale();
        return (doc,target);
    }

    public async Task<HostOffer> InspectHostAsync(AssetReference[] selected,string report,string? client,CancellationToken ct)
    {
        if(IsNativeSelection(selected))return await InspectPackagesAsync(selected,report,client,ct);
        var source=await HostInputs(selected,ct);
        var (doc,target)=await ReadObservation(report,source,ct);
        var known=source.Inputs.ToDictionary(i=>i.Item);
        owner.Catalog.RequireArchive(source.Stamp,doc.Operation,doc.Manifest,source.Selected,doc.Host,doc.Project);
        var records=new Dictionary<AssetReference,string>();
        foreach(var row in doc.Items)
        {
            if(!known.TryGetValue(row.Source,out var member) || row.Key!=row.Source.LibraryId+"/"+row.Source.AssetId ||
                !string.Equals(member.Digest,row.Sha256,StringComparison.OrdinalIgnoreCase) ||
                !Guid.TryParseExact(row.Owner,"N",out _) || row.Format!=member.Format ||
                row.Action is not ("create" or "reuse") || (row.Action=="create")!=(row.Owner==doc.Operation) ||
                row.Object!=Path.GetFileNameWithoutExtension(member.SourceKey) || !ArchiveFiles.Key(row.Object) ||
                row.Facts.ValueKind!=JsonValueKind.Object || !row.Facts.TryGetProperty("kind",out var kind) ||
                kind.ValueKind!=JsonValueKind.String || kind.GetString()!=(row.Format is "glb" or "fbx"?"mesh":"image"))throw Stale();
            string objectName=doc.Host=="ue"?row.Facts.GetProperty("folder").GetString()+"/"+row.Object+"."+row.Object:row.Object;
            var evidence=new HostEvidence(row.Source,doc.Operation,doc.Host,doc.HostVersion,doc.Project,
                objectName,row.Format,row.Action,doc.VerifiedUtc);
            if(!records.TryAdd(row.Source,JsonSerializer.Serialize(evidence)))throw Stale();
        }
        if(records.Count!=known.Count)throw Stale();
        string ticket=Token();
        return Remember(new(ticket,"receipt",target,doc.Items.Select(i=>i.Object+" · "+i.Format+" · "+i.Action).ToArray(),0),
            client,source,async token=>
            {
                var again=await ReadObservation(report,source,token);
                if(again.Target!=target || Digest(again.Data)!=Digest(doc))throw Stale();
                token.ThrowIfCancellationRequested();
                owner.Catalog.SaveHostUsage(source.Stamp,doc.Operation,doc.Manifest,doc.Project,records);
                int count=doc.Items.Count(i=>i.Action=="create");
                return new(ticket,"historical_receipt",count,records.Count-count,0,0,false);
            });
    }

    public HostEvidence[] Usage(AssetReference asset,CatalogStamp stamp)=>
        owner.Catalog.HostUsage(stamp,asset).Select(s=>JsonSerializer.Deserialize<HostEvidence>(s)??throw Stale())
            .Where(h=>h.Asset==asset).ToArray();
}
