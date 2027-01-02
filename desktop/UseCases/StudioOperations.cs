using System.Text.Json;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.UseCases;

public sealed partial class AuthorizedReads
{
    readonly SemaphoreSlim studioGate=new(1,1);
    readonly Dictionary<string,(string Input,ReadReply Result)> studioReceipts=new(StringComparer.Ordinal);
    bool Granted(StudioGrant flag)=>studio?.Grants.HasFlag(flag)==true;
    async Task<ReadReply> StudioAsync(ReadCall call,CatalogStamp stamp,CatalogPack[] allowed,
        CancellationToken ct)
    {
        var action=StudioAction.Require(call.Tool,call.Action);
        if(studio==null)throw new ReadFailure("not_available");
        StudioPolicy.Require(studio.Grants,action);
        if(call!=new ReadCall(call.Tool,Action:call.Action,Members:call.Members,Options:call.Options,
            RequestId:action.Write?call.RequestId:null) || action.Write && (call.RequestId is not {Length:32} id ||
            !id.All(char.IsAsciiHexDigitLower)))throw new ReadFailure("invalid_input");
        var args=action.Parse(call.Options);
        var members=call.Members??[];
        if(members.Length<action.Min || members.Length>action.Max || args.Offset is <0 or >1000000 ||
            members.Any(m=>m==null) || members.Distinct().Count()!=members.Length)throw new ReadFailure("invalid_input");
        var items=members.Select(m=>handles.Lookup(m.AssetId,m.Revision)).ToArray();
        bool render=action.Grant==StudioGrant.Render;
        async Task Check(CancellationToken token)
        {
            await snapshot.FinishAsync(stamp,token,render);
            await snapshot.PacksAsync(stamp,token);
            foreach(var item in items)
            {
                await snapshot.ResolveAsync(item,stamp,token);
                if(action.Inputs && !snapshot.CanUseInputs(item,stamp,token))throw new ReadFailure("not_available");
            }
            await snapshot.FinishAsync(stamp,token,render);
        }
        async Task<MemberToken> Expose(AssetReference reference,CancellationToken token)
        {
            await snapshot.ResolveAsync(reference,stamp,token);
            var pair=handles.Expose(reference);
            return new(pair.Id,pair.Revision);
        }
        if(call.Members!=null && members.Length==0)throw new ReadFailure("invalid_input");
        await studioGate.WaitAsync(ct);
        try
        {
            await Check(ct);
            string input=JsonSerializer.Serialize(call);
            if(call.RequestId is {} key)
            {
                if(studioReceipts.TryGetValue(key,out var old))
                {
                    if(old.Input!=input)throw new ReadFailure("operation_mismatch");
                    return old.Result;
                }
                if(studioReceipts.Count>=256)throw new ReadFailure("over_budget");
                // Never replay an interrupted write even after losing its response.
                studioReceipts.Add(key,(input,new("outcome_unknown")));
            }
            var work=new StudioRequest(action,args,items,stamp,allowed.Select(p=>p.Key).ToArray(),
                Check,Expose,Guid.NewGuid().ToString("N"));
            var reply=await studio.Run(work,ct);
            if(reply.Original!=null || reply.Png!=null && (!render || reply.Png.Length>512*1024) ||
                reply.Data is {} data && JsonSerializer.SerializeToUtf8Bytes(data).Length>196608)
                throw new ReadFailure("over_budget");
            if(!action.Write)await Check(ct);
            if(call.RequestId!=null)studioReceipts[call.RequestId]=(input,reply);
            return reply;
        }
        finally {studioGate.Release();}
    }
}
