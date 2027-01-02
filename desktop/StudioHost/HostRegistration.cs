using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

internal sealed record SessionBinding(HostSession Endpoint,long ExpiresUtc);

// The receiver holds byte 0 until disconnect or process exit. The remaining bytes identify this
// registration. A live lease only makes a target selectable. It never approves a transfer or import.
internal sealed record HostRegistration(string Directory,string RootId,HostSession Endpoint,
    Identity Marker,string DescriptorSha)
{
    const string Prefix="SceneTroveSession-";
    const string Descriptor="session.json";
    static readonly JsonSerializerOptions Json=new()
    {
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=4
    };

    internal static bool Supported(HostSession endpoint)=>
        endpoint.Protocol==1 && Guid.TryParseExact(endpoint.Session,"N",out var id) && id!=Guid.Empty &&
        id.ToString("N")==endpoint.Session && endpoint.Project is {Length:64} && endpoint.Project.All(char.IsAsciiHexDigitLower) &&
        endpoint.Name is {Length:>0 and <=120} && ArchiveFiles.Key(endpoint.Name) && !endpoint.Name.Contains('/') &&
        !endpoint.Name.Any(c=>char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format) &&
        (endpoint is {Host:"ue",Version:"5.9.0",Preset:"static-fbx-png" or "ue-static-v2"} &&
            endpoint.Name.EndsWith(".uproject",StringComparison.OrdinalIgnoreCase) ||
         endpoint is {Host:"blender",Version:"5.2.3",Preset:"static-glb-png"} &&
            endpoint.Name.EndsWith(".blend",StringComparison.OrdinalIgnoreCase));

    static HostRegistration Read(string folder)
    {
        if(!OperatingSystem.IsWindows())throw new ReadFailure("platform_unverified");
        using var root=new ArchiveFiles.Folder(folder);
        var encoded=root.Small(Descriptor,2048);
        var data=JsonSerializer.Deserialize<HostSession>(encoded,Json)??throw new ReadFailure("host_disconnected");
        if(!Supported(data) || Path.GetFileName(root.Name)!=Prefix+data.Session)
            throw new ReadFailure("unsupported_host");
        string file=Path.Combine(root.Name,"session.lock");
        if(new FileInfo(file).LinkTarget!=null)throw new ReadFailure("unsafe_path");
        using var lease=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,1,FileOptions.RandomAccess);
        var identity=FileIdentity.Inspect(lease.SafeFileHandle,file,false);
        LegacyEvidence.SingleStream(lease.SafeFileHandle);
        Span<byte> session=stackalloc byte[32];
        if(identity.Length!=33 || RandomAccess.Read(lease.SafeFileHandle,session,1)!=session.Length ||
            !session.SequenceEqual(Encoding.ASCII.GetBytes(data.Session)))throw new ReadFailure("host_disconnected");
        try {RandomAccess.Read(lease.SafeFileHandle,session[..1],0);}
        catch(IOException error) when((error.HResult&65535)==33)
        {
            return new(root.Name,root.Identity.Value,data,identity,ArchivePreflight.Hash(encoded));
        }
        throw new ReadFailure("host_disconnected");
    }

    internal static HostRegistration[] Discover(string directory,CancellationToken ct)
    {
        using var root=new ArchiveFiles.Folder(directory);
        var candidates=System.IO.Directory.EnumerateDirectories(root.Name,Prefix+"*",SearchOption.TopDirectoryOnly)
            .Where(p=>Guid.TryParseExact(Path.GetFileName(p)[Prefix.Length..],"N",out _)).Take(65).ToArray();
        if(candidates.Length>64)throw new ReadFailure("over_budget");
        var result=new List<HostRegistration>();
        foreach(string candidate in candidates)
        {
            ct.ThrowIfCancellationRequested();
            try {result.Add(Read(candidate));}
            catch(Exception e) when(e is ReadFailure or JsonException or IOException or UnauthorizedAccessException)
            {
                // A missing or unverified peer must not affect the others or stand in for a prior target.
            }
        }
        return result.OrderBy(r=>r.Endpoint.Host,StringComparer.Ordinal).ThenBy(r=>r.Endpoint.Name,StringComparer.Ordinal)
            .ThenBy(r=>r.Endpoint.Session,StringComparer.Ordinal).ToArray();
    }

    internal void Check()
    {
        try
        {
            if(Read(Directory)==this)return;
        }
        catch(Exception e) when(e is ReadFailure or JsonException or IOException or UnauthorizedAccessException) { }
        throw new ReadFailure("host_disconnected");
    }
}

internal sealed partial class ProjectDelivery : IHostSessions
{
    readonly Dictionary<string,HostRegistration> connections=[];
    string? chosenSession;

    public Task<ConnectedHost[]> DiscoverAsync(string directory,CancellationToken ct)=>Task.Run(()=>
    {
        FileTransfer.Protect(FileIdentity.Plain(directory));
        var peers=HostRegistration.Discover(directory,ct);
        if(peers.Any(p=>p.Endpoint.Host=="ue" && EditorMailbox.Exists(p)))Watch(directory);
        lock(sync)
        {
            if(closed)throw Unavailable();
            // Keep already approved targets immutable. An explicitly forgotten connection loses
            // all of its outstanding plans. Never replace a vanished selection with another peer.
            var stale=connections.Where(p=>Path.GetDirectoryName(p.Value.Directory)==directory &&
                !peers.Contains(p.Value)).Select(p=>p.Key).ToArray();
            foreach(var key in stale)connections.Remove(key);
            var output=new List<ConnectedHost>();
            foreach(var peer in peers)
            {
                string? key=connections.FirstOrDefault(p=>p.Value==peer).Key;
                if(key==null)
                {
                    if(connections.Count>=64)throw new ReadFailure("over_budget");
                    connections.Add(key=Token(),peer);
                }
                bool picked=chosenSession==peer.Endpoint.Session || chosenSession==null && peers.Length==1;
                output.Add(new(key,peer.Endpoint,picked));
            }
            return output.ToArray();
        }
    },ct);

    public void Forget(string connection)
    {
        lock(sync)
        {
            if(!connections.Remove(connection))throw Unavailable();
            chosenSession="";
        }
    }

    public async Task<HostOffer> PrepareSendAsync(AssetReference[] selected,string connection,string? client,CancellationToken ct,bool wholeGroup=false)
    {
        HostRegistration receiver;
        lock(sync)
        {
            if(closed || !connections.TryGetValue(connection,out receiver!))throw Unavailable();
            chosenSession=receiver.Endpoint.Session;
        }
        void Live()
        {
            lock(sync)
                if(closed || !connections.TryGetValue(connection,out var current) || current!=receiver)
                    throw new ReadFailure("host_disconnected");
            receiver.Check();
        }
        Live();
        bool native=IsNativeSelection(selected);
        if(wholeGroup && !native || native && receiver.Endpoint is not {Host:"ue",Preset:"ue-static-v2"})
            throw new ReadFailure("unsupported_file");
        var source=native?await inputs.ReadAsync(selected,wholeGroup,ct,true):await HostInputs(selected,ct);
        var packages=native?NativeSet.Prepare(owner,source,wholeGroup):null;
        if((native || source.Inputs.Any(f=>f.Format=="fbx"))!=(receiver.Endpoint.Host=="ue"))
            throw new ReadFailure("unsupported_file");
        var binding=new SessionBinding(receiver.Endpoint,DateTimeOffset.UtcNow.ToUnixTimeSeconds()+300);
        void Current()
        {
            if(DateTimeOffset.UtcNow.ToUnixTimeSeconds()>=binding.ExpiresUtc)throw Stale();
            Live();
        }
        return await PrepareFilesCoreAsync(source,receiver.Directory,client,ct,binding,Current,packages);
    }
}
