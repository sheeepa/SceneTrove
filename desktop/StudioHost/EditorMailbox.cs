using System.IO.MemoryMappedFiles;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.StudioHost;

internal sealed record NavigationFile(string Key,string Stamp)
{
    internal static string Fingerprint(SourceFile f)=>$"{f.Identity}-{f.Modified:X16}-{f.Bytes:X16}";
}

internal sealed record NavigationPacket(string Session,string Project,string Id,string Action,long Expires,
    NavigationFile[] Items);

// Each call holds the session mutex for one bounded memory copy only. Never wait on the
// UI thread, execute arbitrary messages, send absolute paths, or write into an engine project.
internal static class EditorMailbox
{
    internal const int Slot=65536;
    internal static string Name(string session)=>@"Local\SceneTrove.Nav.1."+session;
    static readonly JsonSerializerOptions Json=new(){AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=5,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    static long Now=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    static T Locked<T>(HostRegistration peer,Func<MemoryMappedViewAccessor,T> action)
    {
        if(!OperatingSystem.IsWindows())throw new ReadFailure("platform_unverified");
        var name=Name(peer.Endpoint.Session);
        try
        {
            using var guard=Mutex.OpenExisting(name+".Guard");
            using var section=MemoryMappedFile.OpenExisting(name,MemoryMappedFileRights.ReadWrite);
            using var view=section.CreateViewAccessor(0,Slot*2,MemoryMappedFileAccess.ReadWrite);
            try
            {
                if(!guard.WaitOne(100))throw new ReadFailure("busy");
            }
            catch(AbandonedMutexException){guard.ReleaseMutex();throw new ReadFailure("host_disconnected");}
            try {return action(view);}
            finally {guard.ReleaseMutex();}
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {throw new ReadFailure("host_disconnected");}
    }

    internal static bool Exists(HostRegistration peer)
    {
        if(!OperatingSystem.IsWindows())return false;
        try
        {
            using var map=MemoryMappedFile.OpenExisting(Name(peer.Endpoint.Session),MemoryMappedFileRights.ReadWrite);
            return true;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException){return false;}
    }

    internal static NavigationPacket Read(MemoryMappedViewAccessor view,int offset)
    {
        int size=view.ReadInt32(offset+4);
        if(size is <=0 or >Slot-8)throw new ReadFailure("invalid_input");
        var data=new byte[size];
        if(view.ReadArray(offset+8,data,0,size)!=size)throw new ReadFailure("invalid_input");
        return JsonSerializer.Deserialize<NavigationPacket>(data,Json)??throw new ReadFailure("invalid_input");
    }

    internal static void Post(MemoryMappedViewAccessor view,int offset,NavigationPacket message)
    {
        var data=JsonSerializer.SerializeToUtf8Bytes(message,Json);
        if(data.Length>Slot-8)throw new ReadFailure("over_budget");
        view.WriteArray(offset+8,data,0,data.Length);
        view.Write(offset+4,data.Length);
        view.Write(offset,1);
    }

    internal static async Task SelectAsync(HostRegistration peer,NavigationFile[] entries,Action check,CancellationToken ct)
    {
        var message=new NavigationPacket(peer.Endpoint.Session,peer.Endpoint.Project,Guid.NewGuid().ToString("N"),
            "select",Now+5,entries);
        check();
        Locked(peer,view=>
        {
            ct.ThrowIfCancellationRequested();
            if(view.ReadInt32(0)==1 && Read(view,0).Expires>Now)throw new ReadFailure("busy");
            Post(view,0,message);
            return true;
        });
        try
        {
            while(Now<=message.Expires)
            {
                await Task.Delay(50,ct).ConfigureAwait(false);
                int state=Locked(peer,view=>
                {
                    if(Read(view,0).Id!=message.Id)throw new ReadFailure("stale_snapshot");
                    return view.ReadInt32(0);
                });
                if(state==1)continue;
                check();
                if(state!=2)throw new ReadFailure("not_available");
                return;
            }
            throw new ReadFailure("timeout");
        }
        finally
        {
            try {Locked(peer,v=>{if(Read(v,0).Id==message.Id)v.Write(0,0);return true;});}
            catch(Exception e) when(e is ReadFailure or JsonException) { /* Bounded by expiry. */ }
        }
    }

    internal static NavigationPacket? Incoming(HostRegistration peer)=>Locked<NavigationPacket?>(peer,v=>
    {
        if(v.ReadInt32(Slot)!=1)return null;
        try
        {
            var packet=Read(v,Slot);
            if(packet.Session==peer.Endpoint.Session && packet.Project==peer.Endpoint.Project &&
                Guid.TryParseExact(packet.Id,"N",out _) && packet.Action is "asset" or "pack" &&
                packet.Expires>Now && packet.Expires<=Now+10 && packet.Items is [{Key.Length:>0,Stamp.Length:>0}])
                return packet;
        }
        catch(Exception e) when(e is ReadFailure or JsonException){}
        v.Write(Slot,3);
        return null;
    });

    internal static void Reply(HostRegistration peer,string id,bool accepted)=>Locked(peer,v=>
    {
        if(v.ReadInt32(Slot)==1 && Read(v,Slot).Id==id)v.Write(Slot,accepted?2:3);
        return true;
    });
}
