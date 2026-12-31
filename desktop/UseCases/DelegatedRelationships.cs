using System.Text.Json;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.UseCases.OrganizationMapping;

namespace SceneTrove.UseCases;

public sealed partial class RelationService
{
    internal sealed class Connection(RelationService service,IEditReceipts receipts,Action<AssetReference,CancellationToken> verify,
        ReadSnapshot snapshot,IReadScope scope,EditOwner owner,string range)
    {
        const string Tool="link_assets";
        sealed record Review(string Input,string Plan,long Version,CatalogStamp Stamp,long Until);
        readonly Dictionary<string,Review> plans=[];
        static bool Key(string? value)=>value is {Length:32} && value.All(char.IsAsciiHexDigitLower);
        static ReadReply Reply(object value)=>new(Data:JsonSerializer.SerializeToElement(value));
        static ReadReply Result(EditReceipt r)=>Reply(new {state=r.Undo?"undone":"applied",request_id=r.Request});

        public async Task<ReadReply> ExecuteAsync(ReadCall call,AssetReference first,AssetReference second,
            CatalogStamp stamp,CancellationToken ct)
        {
            if(!scope.Restricted || call.Tool!=Tool) throw new ReadFailure("not_available");
            string? kind=call.Relation, id=call.RequestId;
            bool undo=kind=="undo";
            if (kind is not ("representation" or "version" or "same" or "derived" or "prefer" or "decline" or "detach" or "undo") ||
                id==null || !Key(id) || first==second || (undo ? !Key(call.UndoOf) || call.UndoOf==id : call.UndoOf!=null) ||
                call.Action is not ("preview" or "apply" or "status") ||
                (call.Action=="apply" ? !Key(call.PlanId):call.PlanId!=null)) throw new ReadFailure("invalid_input");
            string input=Digest(Tool,0,new {first,second,kind,call.UndoOf});
            void Guard(CatalogStamp value)
            {
                ct.ThrowIfCancellationRequested();
                scope.Check(value);
                if(value!=stamp) throw new ReadFailure("stale_snapshot");
            }

            await service.writer.WaitAsync(ct);
            try
            {
                foreach(var item in new[]{first,second})
                {
                    var row=await snapshot.ResolveAsync(item,stamp,ct);
                    if (row.Item.OfflineCheckedUtc!=null || !snapshot.CanUseInputs(item,stamp,ct))
                        throw new ReadFailure("not_available");
                    verify(item,ct);
                }
                await snapshot.FinishAsync(stamp,ct);
                EditReceipt? Find(string key)=>receipts.FindEdit(stamp,owner.Id,range,Tool,key);
                if (Find(id) is {} done)
                {
                    if (done.Digest!=input || done.Target!=first ||
                        call.Action=="apply" && done.Operation!=call.PlanId) throw new ReadFailure("operation_mismatch");
                    return Result(done);
                }
                if(call.Action=="status") throw new ReadFailure("not_available");
                var view=await service.ReadAsync(ct);
                Guard(view.Stamp);
                if(undo && (Find(call.UndoOf!) is not {Undo:false} prior || prior.Target!=first ||
                    prior.Version!=view.Version)) throw new ReadFailure("stale_snapshot");

                if(plans.TryGetValue(id,out var plan))
                {
                    if(plan.Input!=input) throw new ReadFailure("operation_mismatch");
                    if(plan.Stamp!=stamp || plan.Version!=view.Version || plan.Until<=Environment.TickCount64)
                    {
                        plans.Remove(id);
                        throw new ReadFailure("stale_snapshot");
                    }
                }
                if(call.Action=="apply" && (plan==null || plan.Plan!=call.PlanId)) throw new ReadFailure("stale_snapshot");
                plan??=new(input,Guid.NewGuid().ToString("N"),view.Version,stamp,Environment.TickCount64+300000);
                var decision=service.Decisions.Decide(view,view.Version,plan.Plan,first,second,kind,scope.Allowed);
                if(decision.Replayed) throw new ReadFailure("operation_mismatch");
                await snapshot.FinishAsync(stamp,ct);
                if (call.Action=="preview")
                {
                    if(!plans.ContainsKey(id) && plans.Count>=16) plans.Remove(plans.First().Key);
                    plans[id]=plan;
                    return Reply(new {state="planned",request_id=id,plan_id=plan.Plan,relation=kind,
                        originals_changed=false,licenses_copied=false,fixed_references_changed=false});
                }
                foreach(var item in new[]{first,second}) verify(item,ct);
                var receipt=new EditReceipt(owner,range,Tool,id,input,first,plan.Plan,view.Version+1,undo);
                receipts.SaveLink(stamp,view.Version,decision.Document,second,new(receipt,Guard),ct);
                plans.Remove(id);
                return Result(receipt);
            }
            finally{service.writer.Release();}
        }
    }
}
