using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.UseCases;

public sealed record BasketRow(AssetReference Asset,string Name,string Kind);
public sealed record BasketSlice(long Version,BasketRow[] Rows);
public sealed record BasketResult(string State,string Request,int Count,string? Plan=null);

public interface IClientBasket
{
    bool SaveCollection {get;}
    BasketSlice Read(CatalogStamp stamp,CancellationToken ct);
    BasketResult Change(ReadCall call,AssetReference? asset,CatalogStamp stamp,CancellationToken ct);
}

public interface IApprovedBaskets
{
    ClientIdentity[] Owners(CatalogStamp stamp);
    IClientBasket Bind(EditOwner owner,string range,IReadScope scope,bool saveCollection);
}

public sealed partial class AuthorizedReads
{
    ReadReply Basket(ReadCall call,CatalogStamp stamp,SearchVersion index,string filter,
        ReadHandles.Cursor? cursor,int limit,CancellationToken ct)
    {
        var basket=operations?.Basket??throw new ReadFailure("not_available");
        if (call.Action=="list")
        {
            if (call with {Cursor=null,Limit=null}!=new ReadCall("selection_basket",Action:"list"))
                throw new ReadFailure("invalid_input");
            var result=basket.Read(stamp,ct);
            if(cursor!=null && (cursor.List!=result.Version.ToString() || result.Rows.Length!=cursor.Total))
                throw new ReadFailure("stale_snapshot");
            int offset=cursor?.Offset??0;
            var rows=result.Rows.Skip(offset).Take(limit).Select(row=>
            {
                var key=handles.Expose(row.Asset);
                return new {asset_id=key.Id,revision=key.Revision,name=Label(row.Name),kind=Label(row.Kind)};
            }).ToArray();
            return Data(new {items=rows,next_cursor=handles.Next(filter,stamp,index,result.Version.ToString(),offset+rows.Length,result.Rows.Length)});
        }
        AssetReference? target=call.AssetId==null && call.Revision==null ? null : handles.Lookup(call.AssetId,call.Revision);
        var receipt=basket.Change(call,target,stamp,ct);
        return Data(new {state=receipt.State,request_id=receipt.Request,count=receipt.Count,plan_id=receipt.Plan});
    }
}
