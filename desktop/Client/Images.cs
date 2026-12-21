using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class CoreHost : IImages
{
    public long CorePrivate=>Running?child!.PrivateMemorySize64:0;
    public int CoreHandles=>Running?child!.HandleCount:0;
    public long CoreMemory => Running ? ReadMemory() : 0;
    long ReadMemory() { child!.Refresh(); return child.WorkingSet64; }
    public Task<byte[]> ThumbnailAsync(Asset asset, CancellationToken ct) => Client.ThumbnailAsync(asset, ct);
}
public sealed partial class CoreClient : IImages
{
    public async Task<byte[]> ThumbnailAsync(Asset asset, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"assets/{Uri.EscapeDataString(asset.AssetId)}/thumb?rev={asset.Rev}");
        var id = Guid.NewGuid().ToString("N");
        request.Headers.Add("Request-Id", id);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(6));
        using var response = await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,limit.Token).ConfigureAwait(false);
        if(response.StatusCode==System.Net.HttpStatusCode.NotFound)return [];
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "image/png" ||
            response.Headers.GetValues("X-Instance").Single() != instance ||
            response.Headers.GetValues("Request-Id").Single() != id) throw new InvalidDataException(TextOf("缩略图读取失败。"));
        if(response.Content.Headers.ContentLength is not long length || length is <1 or >8*1024*1024)
            throw new InvalidDataException(TextOf("缩略图长度异常"));
        await using var input=await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
        var result=GC.AllocateUninitializedArray<byte>((int)length);
        await input.ReadExactlyAsync(result.AsMemory(),limit.Token).ConfigureAwait(false);
        return result;
    }
}
