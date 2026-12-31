using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.UseCases;

public interface IClientProducts : IPrimaryPacks
{
    Task<PrimaryPreview> PreviewAsync(PrimaryEdit edit,string request,CancellationToken ct);
    Task<PrimaryResult> CommitAsync(string? ticket,string? request,PrimaryEdit? edit,AssetReference? status,CancellationToken ct);
}

public sealed partial class AuthorizedReads
{
    async Task<ReadReply> ProductsAsync(ReadCall call,CatalogStamp stamp,CancellationToken ct)
    {
        var products=operations?.Products??throw new ReadFailure("not_available");
        var head=handles.Lookup(call.AssetId,call.Revision);
        await snapshot.ResolveAsync(head,stamp,ct);
        if(call.Action=="read")
        {
            if(call!=new ReadCall("organize_pack",AssetId:call.AssetId,Revision:call.Revision,Action:"read"))
                throw new ReadFailure("invalid_input");
            var view=await products.ReadAsync(head,ct);
            return Data(new {product=Label(view.Member.Product),members=view.Members.Length,
                tags=view.Member.Tags,common_tags=view.Common?.Tags??[],excluded_tags=view.Member.Exclusions,
                description_excluded=view.Member.DescriptionExcluded,fixed_member=view.Member.Fixed,can_undo=view.CanUndo});
        }
        if(call.RequestId is not {Length:32} request || !request.All(char.IsAsciiHexDigitLower) ||
            !Guid.TryParseExact(request,"N",out var value) || value==Guid.Empty)
            throw new ReadFailure("invalid_input");
        if(call.Action=="status")
        {
            if(call!=new ReadCall("organize_pack",AssetId:call.AssetId,Revision:call.Revision,Action:"status",RequestId:request))
                throw new ReadFailure("invalid_input");
            var done=await products.CommitAsync(null,request,null,head,ct);
            return Data(new {request_id=request,state=done.State,plan_id=done.Operation});
        }
        if(call.Action is not ("preview" or "apply") || call.Change==null ||
            (call.Action=="apply")!=(call.PlanId!=null) || call.Members is {Length:0 or >127} ||
            call!=new ReadCall("organize_pack",AssetId:call.AssetId,Revision:call.Revision,Change:call.Change,
                Tag:call.Tag,PeerId:call.PeerId,PeerRevision:call.PeerRevision,RequestId:request,Action:call.Action,
                PlanId:call.PlanId,Members:call.Members,Product:call.Product))
            throw new ReadFailure("invalid_input");
        AssetReference? peer=call.PeerId==null && call.PeerRevision==null?null:handles.Lookup(call.PeerId,call.PeerRevision);
        var members=(call.Members??[]).Select(m=>handles.Lookup(m.AssetId,m.Revision)).Prepend(head).ToArray();
        foreach(var item in members)await snapshot.ResolveAsync(item,stamp,ct);
        if(peer is {} target)await snapshot.ResolveAsync(target,stamp,ct);
        var edit=new PrimaryEdit(call.Change,members,call.Product,peer,call.Tag);
        if(call.Action=="preview")
        {
            var review=await products.PreviewAsync(edit,request,ct);
            return Data(new {request_id=request,state="preview",plan_id=review.Ticket,count=review.Count,
                sampled=review.Count>4,changes=review.Differences.Take(4).Select(d=>new {
                    name=Label(d.Before.Name),before=Label(d.Before.Product),after=Label(d.After.Product),
                    added=d.After.Tags.Except(d.Before.Tags).Take(8).ToArray(),
                    removed=d.Before.Tags.Except(d.After.Tags).Take(8).ToArray()}).ToArray()});
        }
        var result=await products.CommitAsync(call.PlanId,request,edit,null,ct);
        return Data(new {request_id=request,state=result.State,plan_id=result.Operation});
    }
}
