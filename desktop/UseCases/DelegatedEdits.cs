using System.Text.Json;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.UseCases.OrganizationMapping;

namespace SceneTrove.UseCases;

// Bind a trusted desktop approval to the same edit, validation and undo operations as the UI.
// Pending confirmation belongs to the connection. Only committed receipts survive a disconnect.
public sealed class ApprovedOrganization(OrganizationService service,IEditReceipts receipts,IAssetRights rights,
    Action<AssetReference,CancellationToken> verify,RelationService? relations=null,
    Func<EditOwner,string,IReadScope,IClientProducts>? products=null)
{
    public bool SupportsProducts=>products!=null;
    public IApprovedBaskets? Baskets { get;private set; }
    public void AttachBaskets(IApprovedBaskets baskets)
    {
        if(Baskets!=null) throw new InvalidOperationException();
        Baskets=baskets;
    }
    public ClientIdentity[] Owners(CatalogStamp stamp) =>
        receipts.Owners(stamp).Select(o=>new ClientIdentity(o.Id,o.Label))
            .Concat(Baskets?.Owners(stamp)??[]).DistinctBy(p=>p.Id).ToArray();

    public Connection Bind(ReadSnapshot snapshot,IReadScope scope,ClientApproval approval)
    {
        if (!scope.Restricted) throw new ReadFailure("not_available");
        var person=new EditOwner(approval.ResumeClientId??Guid.NewGuid().ToString("N"),approval.Client??"");
        var range=Digest("library-packs",0,scope.Allowed.OrderBy(p=>p.SourceId,StringComparer.Ordinal)
            .ThenBy(p=>p.PackId,StringComparer.Ordinal).Select(p=>new {p.SourceId,p.PackId}).ToArray());
        return new Connection(service,receipts,rights,verify,snapshot,scope,approval,person,range)
        {
            Products=approval.Products?products?.Invoke(person,range,scope):null,
            Basket=approval.Basket?Baskets?.Bind(person,range,scope,approval.SaveCollection):null,
            Links=approval.Relationships && relations!=null ?
                new RelationService.Connection(relations,receipts,verify,snapshot,scope,person,range):null
        };
    }

    public sealed class Connection(OrganizationService service,IEditReceipts receipts,IAssetRights rights,
        Action<AssetReference,CancellationToken> verify, ReadSnapshot snapshot,IReadScope scope,
        ClientApproval grant,EditOwner owner,string range)
    {
        const string Action="organize_asset";
        sealed record Pending(string Input,string Operation,long Version,CatalogStamp Stamp,long Expires);
        readonly Dictionary<string,Pending> plans=new(StringComparer.Ordinal);
        readonly SemaphoreSlim serial=new(1,1);
        internal IClientProducts? Products {get;init;}
        internal IClientBasket? Basket {get;init;}
        internal RelationService.Connection? Links {get;init;}
        public bool Organize=>grant.Organize;
        public bool CheckExport=>grant.CheckExport;

        static ReadReply Result<T>(T data)=>new(Data:JsonSerializer.SerializeToElement(data));
        static ReadReply Result(EditReceipt r)=>Result(new
            {state=r.Undo?"undone":"applied",request_id=r.Request,operation=r.Operation});
        static bool Id(string? value)=>value is {Length:32} && value.All(char.IsAsciiHexDigitLower);
        static bool Field(string? value,int limit)=>!string.IsNullOrWhiteSpace(value) &&
            value.Length<=limit && !value.Any(char.IsControl);

        public async Task<ReadReply> ExecuteAsync(ReadCall call,AssetReference asset,CatalogStamp stamp,CancellationToken ct)
        {
            if (!scope.Restricted || !(call.Tool switch {Action=>Organize,"check_export"=>CheckExport,_=>false}))
                throw new ReadFailure("not_available");
            await serial.WaitAsync(ct);
            try
            {
                await snapshot.ResolveAsync(asset,stamp,ct);
                verify(asset,ct);
                await snapshot.FinishAsync(stamp,ct);
                if (call.Tool=="check_export")
                {
                    var policy=await rights.ReadAsync(asset,ct);
                    return Result(new {mode="preflight",written=false,dependencies="not_checked",destination="not_selected",
                        original=policy is {Usage:"no"} or {Processing:"no"}?"blocked":"choose_destination"});
                }
                return await ChangeAsync(call,asset,stamp,ct);
            }
            finally {serial.Release();}
        }

        async Task<ReadReply> ChangeAsync(ReadCall call,AssetReference asset,CatalogStamp stamp,CancellationToken ct)
        {
            var id=call.RequestId;
            bool empty=call.Tag==null && call.DisplayName==null;
            bool field=call.Tag==null ? Field(call.DisplayName,160) : call.DisplayName==null && Field(call.Tag,96);
            bool valid=call.Action switch
            {
                "preview"=>field && call.PlanId==null && call.UndoOf==null,
                "apply"=>field && Id(call.PlanId) && call.UndoOf==null,
                "status"=>empty && call.PlanId==null && call.UndoOf==null,
                "undo"=>empty && call.PlanId==null && Id(call.UndoOf) && id!=call.UndoOf,
                _=>false
            };
            if(id==null || !Id(id) || !valid) throw new ReadFailure("invalid_input");
            var input=Digest(Action,0,new {asset,call.Tag,call.DisplayName,call.UndoOf});
            EditReceipt? Get(string key)=>receipts.FindEdit(stamp,owner.Id,range,Action,key);
            if(Get(id) is {} done)
            {
                if (done.Target!=asset) throw new ReadFailure("not_available");
                if (call.Action!="status" && (done.Digest!=input ||
                    call.Action=="apply" && done.Operation!="edit-"+call.PlanId))
                    throw new ReadFailure("operation_mismatch");
                return Result(done);
            }
            if(call.Action=="status") throw new ReadFailure("not_available");
            void Guard(CatalogStamp actual)
            {
                ct.ThrowIfCancellationRequested();
                scope.Check(actual);
                if (stamp!=actual) throw new ReadFailure("stale_snapshot");
            }
            if (plans.TryGetValue(id,out var pending) && pending.Input!=input)
                throw new ReadFailure("operation_mismatch");
            if (call.Action=="undo")
            {
                var prior=Get(call.UndoOf!);
                if (prior==null || prior.Undo || prior.Target!=asset) throw new ReadFailure("not_available");
                var undo=new EditReceipt(owner,range,Action,id,input,asset,Guid.NewGuid().ToString("N"),prior.Version+1,true);
                verify(asset,ct);
                await service.Edits.UndoAsync(prior.Version,undo.Operation,ct,new(undo,Guard));
                return Result(undo);
            }
            if (pending!=null && (pending.Expires<=Environment.TickCount64 || pending.Stamp!=stamp))
            {
                plans.Remove(id);
                throw new ReadFailure("stale_snapshot");
            }
            if (call.Action=="preview")
            {
                if (pending==null)
                {
                    var current=await service.ReadAsync([asset],ct);
                    var patch=new MetadataPatch(AddTags:call.Tag==null?null:[call.Tag],Title:call.DisplayName);
                    var preview=await service.PreviewAsync([asset],patch,current.Version,ct);
                    await snapshot.FinishAsync(stamp,ct);
                    if(plans.Count>=16) plans.Remove(plans.First().Key);
                    plans.Add(id,pending=new(input,preview.Operation,preview.Version,stamp,Environment.TickCount64+300000));
                }
                return Result(new {state="planned",request_id=id,plan_id=pending.Operation[5..],
                    add_tag=call.Tag,display_name=call.DisplayName});
            }
            if(pending==null || pending.Operation!="edit-"+call.PlanId) throw new ReadFailure("stale_snapshot");
            var receipt=new EditReceipt(owner,range,Action,id,input,asset,pending.Operation,pending.Version+1,false);
            verify(asset,ct);
            await service.Edits.ApplyAsync(pending.Operation,ct,new(receipt,Guard));
            plans.Remove(id);
            return Result(receipt);
        }
    }
}
