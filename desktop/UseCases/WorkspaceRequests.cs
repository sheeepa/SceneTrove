using System.Text.Json;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.UseCases;

// Per grant. Review can outlive the RPC, but never the approval. Polling doesn't submit a second change.
public sealed class WorkspaceRequests(WorkspaceReview review,string client,TimeProvider clock,CancellationToken revoked,bool automatic=false)
{
    public bool Automatic=>automatic;
    sealed class Entry(ReadCall input)
    {
        public readonly ReadCall Input=input;
        public string State="awaiting_review";
    }
    readonly Dictionary<string,Entry> receipts=new(StringComparer.Ordinal);
    readonly Lock gate=new();

    static bool Handle(string? id)=>id is {Length:32} && id.All(char.IsAsciiHexDigitLower);
    static ReadReply Reply(string id,Entry entry)=>new(Data:JsonSerializer.SerializeToElement(
        new {request_id=id,state=entry.State,change=entry.Input.Change}));
    static ReadFailure Invalid()=>new("invalid_input");

    internal async Task<ReadReply> SubmitAsync(ReadCall call,CatalogStamp stamp,CatalogPack[] allowed,
        ReadSnapshot snapshot,ReadHandles handles,CancellationToken ct)
    {
        if(call.RequestId is not {} id || !Handle(id))throw Invalid();
        if(call.Action=="status")
        {
            if(call!=new ReadCall("workspace_request",Action:"status",RequestId:id))throw Invalid();
            lock(gate)return receipts.TryGetValue(id,out var old)?Reply(id,old):throw new ReadFailure("not_available");
        }
        var action=WorkspaceAction.Find(call.Change);
        int count=action.Target switch {WorkspaceTarget.Pair=>2,WorkspaceTarget.Source or WorkspaceTarget.Pack=>1,_=>0};
        var isAsset=action.Target==WorkspaceTarget.Asset;
        if(call!=new ReadCall("workspace_request",Action:"request",RequestId:id,Change:action.Key,
                PackIds:count>0?call.PackIds:null,AssetId:isAsset?call.AssetId:null,Revision:isAsset?call.Revision:null,
                DisplayName:action.Named?call.DisplayName:null) ||
            count>0 && (call.PackIds?.Length!=count || call.PackIds.Distinct().Count()!=count) ||
            action.Named && (string.IsNullOrWhiteSpace(call.DisplayName) || call.DisplayName.Length>80 ||
                call.DisplayName.Any(c=>char.IsControl(c) || c is '/' or '\\' or ':' ||
                    char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)))throw Invalid();

        PackKey Resolve(string token)=>allowed.SingleOrDefault(p=>handles.Pack(p.Key)==token)?.Key
            ??throw new ReadFailure("not_available");
        PackKey? pack=count==0?null:Resolve(call.PackIds![0]);
        PackKey? destination=count==2?Resolve(call.PackIds![1]):null;
        if(destination!=null && pack?.SourceId!=destination.Value.SourceId)throw Invalid();
        AssetReference? item=null;
        if(isAsset)
        {
            item=handles.Lookup(call.AssetId,call.Revision);
            pack=(await snapshot.ResolveAsync(item.Value,stamp,ct)).Pack?.Key??throw new ReadFailure("not_available");
        }
        await snapshot.FinishAsync(stamp,ct);
        var proposal=new WorkspaceProposal(action,stamp,pack,destination,item,call.DisplayName,client);
        Entry pending;
        lock(gate)
        {
            revoked.ThrowIfCancellationRequested();
            if(receipts.TryGetValue(id,out var prior))
            {
                if(prior.Input with {PackIds=null}!=call with {PackIds=null} ||
                    !(prior.Input.PackIds??[]).SequenceEqual(call.PackIds??[]))throw new ReadFailure("operation_mismatch");
                return Reply(id,prior);
            }
            if(receipts.Count>=64)throw new ReadFailure("over_budget");
            if(receipts.Values.Any(x=>x.State is "awaiting_review" or "running"))throw new ReadFailure("busy");
            receipts.Add(id,pending=new(call));
            if(automatic && action.Routine)pending.State="running";
        }
        _=ReviewAsync(proposal,pending,snapshot);
        lock(gate)return Reply(id,pending);
    }

    async Task ReviewAsync(WorkspaceProposal proposal,Entry entry,ReadSnapshot snapshot)
    {
        string state="interrupted";
        try
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3),clock);
            using var life=CancellationTokenSource.CreateLinkedTokenSource(revoked,timeout.Token);
            var ct=life.Token;
            async Task Recheck()
            {
                await snapshot.FinishAsync(proposal.Stamp,ct);
                await snapshot.PacksAsync(proposal.Stamp,ct);
                if(proposal.Asset is {} item)await snapshot.ResolveAsync(item,proposal.Stamp,ct);
                await snapshot.FinishAsync(proposal.Stamp,ct);
            }
            await Recheck();
            state=await review(proposal,Recheck,ct) switch
            {
                WorkspaceDecision.Completed=>"completed",WorkspaceDecision.Declined=>"declined",_=>"interrupted"
            };
        }
        catch(OperationCanceledException){state="expired";}
        catch(ReadFailure failure) when(failure.Code=="stale_snapshot"){state="stale_snapshot";}
        catch(Exception){state="interrupted";}
        finally {lock(gate)entry.State=state;}
    }
}
