using Shijing.Contracts;
namespace Shijing.Client;
public sealed partial class CoreHost:IPacks
{
    public Task<PackList> PacksAsync(CancellationToken ct)=>Client.PacksAsync(ct);
    public Task<Cover> CoverAsync(PackList snapshot,Pack item,CancellationToken ct)=>Client.CoverAsync(snapshot,item,ct);
    public Task PinAsync(Pack item,Asset? asset,string operation,CancellationToken ct)=>Client.PinAsync(item,asset,operation,ct);
}
public sealed partial class CoreClient:IPacks
{
    public Task<PackList> PacksAsync(CancellationToken ct)=>Send<PackList>("packs",ct);
    public Task PinAsync(Pack item,Asset? asset,string operation,CancellationToken ct)=>
        Send<ChangedSource>($"packs/{Uri.EscapeDataString(item.SourceId)}/cover",ct,
            _=>new {assetId=asset?.AssetId,assetRevision=asset?.Rev,expected=item.Revision},operation,HttpMethod.Put);
    public async Task<Cover> CoverAsync(PackList snapshot,Pack item,CancellationToken ct)
    {
        var id=Guid.NewGuid().ToString("N");
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        using var message=new HttpRequestMessage(HttpMethod.Get,$"packs/{Uri.EscapeDataString(item.SourceId)}/cover?scope={snapshot.ScopeEpoch}&rev={snapshot.CatalogRev}");
        message.Headers.Add("Request-Id",id);
        using var resp=await http.SendAsync(message,limit.Token);
        if(!resp.IsSuccessStatusCode)throw new CoreError("ScopeChanged",TextOf("来源发生变化，请刷新资产包。"));
        if(resp.Headers.GetValues("X-Instance").Single()!=instance || resp.Headers.GetValues("Request-Id").Single()!=id)
            throw new InvalidDataException();
        var data=await resp.Content.ReadAsByteArrayAsync(limit.Token);
        if(data.Length>0 && resp.Content.Headers.ContentType?.MediaType!="image/png")throw new InvalidDataException();
        return new(resp.Headers.GetValues("X-Cover").Single(),resp.Headers.GetValues("X-Stale").Single()=="1",data);
    }
}
