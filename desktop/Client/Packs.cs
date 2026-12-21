using Shijing.Contracts;
namespace Shijing.Client;
public sealed partial class CoreHost:IPacks
{
    public Task<FolderChange> CheckChangesAsync(CancellationToken ct)=>Client.CheckChangesAsync(ct);
    public Task<ScanProgress> ScanChangesAsync(SourceItem source,string operation,string ticket,CancellationToken ct)=>
        Client.ScanChangesAsync(source,operation,ticket,ct);
    public Task<PackPanel> ManagePacksAsync(string source,CancellationToken ct)=>Client.ManagePacksAsync(source,ct);
    public Task<PackEffect> ChangePacksAsync(PackChange change,string? op,CancellationToken ct)=>Client.ChangePacksAsync(change,op,ct);
    public Task<PackLocation> ContainingAsync(string assetId,CancellationToken ct)=>Client.ContainingAsync(assetId,ct);
    public Task<DirectoryPage> PackFoldersAsync(PackScope pack,string? sourceId,string? folder,bool objectsOnly,CancellationToken ct)=>
        Client.PackFoldersAsync(pack,sourceId,folder,objectsOnly,ct);
    public Task<PackList> PacksAsync(CancellationToken ct)=>Client.PacksAsync(ct);
    public Task<Cover> CoverAsync(PackList snapshot,Pack item,CancellationToken ct)=>Client.CoverAsync(snapshot,item,ct);
    public Task PinAsync(Pack item,Asset? asset,string operation,CancellationToken ct)=>Client.PinAsync(item,asset,operation,ct);
}
public sealed partial class CoreClient:IPacks
{
    public Task<FolderChange> CheckChangesAsync(CancellationToken ct)=>Send<FolderChange>("packs/poll",ct);
    public Task<ScanProgress> ScanChangesAsync(SourceItem source,string operation,string ticket,CancellationToken ct)=>
        Send<ScanProgress>("sources/scan",ct,_=>new {source.SourceId,source.Revision,ticket},operation);
    public Task<PackPanel> ManagePacksAsync(string source,CancellationToken ct)=>
        Send<PackPanel>($"packs/manage/{Uri.EscapeDataString(source)}",ct);
    public Task<PackEffect> ChangePacksAsync(PackChange change,string? op,CancellationToken ct)=>
        Send<PackEffect>(op==null?"packs/preview":"packs/change",ct,_=>change,op);
    public Task<PackLocation> ContainingAsync(string assetId,CancellationToken ct)=>
        Send<PackLocation>($"packs/for/{Uri.EscapeDataString(assetId)}",ct);
    public Task<DirectoryPage> PackFoldersAsync(PackScope pack,string? sourceId,string? folder,bool objectsOnly,CancellationToken ct)=>
        Send<DirectoryPage>("folders",ct,_=>new {sourceId,folder,objectsOnly,pack.PackId,pack.Generation});
    public Task<PackList> PacksAsync(CancellationToken ct)=>Send<PackList>("packs",ct);
    public Task PinAsync(Pack item,Asset? asset,string operation,CancellationToken ct)=>
        Send<ChangedSource>($"packs/{Uri.EscapeDataString(item.PackId)}/cover",ct,
            _=>new {assetId=asset?.AssetId,assetRevision=asset?.Rev,expected=item.Revision},operation,HttpMethod.Put);
    public async Task<Cover> CoverAsync(PackList snapshot,Pack item,CancellationToken ct)
    {
        var id=Guid.NewGuid().ToString("N");
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(8));
        using var message=new HttpRequestMessage(HttpMethod.Get,$"packs/{Uri.EscapeDataString(item.PackId)}/cover?scope={snapshot.ScopeEpoch}&rev={snapshot.CatalogRev}");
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
