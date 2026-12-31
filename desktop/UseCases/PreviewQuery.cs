using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Preview.Contracts;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.UseCases;

public sealed class PreviewQuery(ReadSnapshot reads, IThumbnailSource source, IPreviewPolicy policy,
    IPreviewEncoder encoder,Func<CatalogItem,string,CancellationToken,Task<byte[]>>? matched=null) : IPreviewQuery
{
    public bool HasMatchedView=>matched!=null;
    public Task<PreviewResult> ReadAsync(AssetReference asset,PreviewSize size,CancellationToken ct)=>
        ReadViewAsync(asset,size,null,ct);
    internal async Task<PreviewResult> ReadViewAsync(AssetReference asset,PreviewSize size,string? view,CancellationToken ct)
    {
        var stamp = await reads.StartAsync(ct, true);
        var (item, _) = await reads.ResolveAsync(asset, stamp, ct);
        if (!reads.CanUseInputs(asset,stamp,ct)) throw new ReadFailure("not_available");
        var png = view==null ? await source.ThumbnailAsync(item, ct) :
            await (matched??throw new ReadFailure("not_available"))(item,view,ct);
        var error = policy.Check(png, false);
        if (size == PreviewSize.Remote && error == null)
        {
            ct.ThrowIfCancellationRequested();
            png = encoder.Encode(png, 512, 512 * 1024);
            error = policy.Check(png, true);
        }
        if (!reads.CanUseInputs(asset,stamp,ct)) throw new ReadFailure("not_available");
        await reads.FinishAsync(stamp, ct, true);
        return error == null ? new(png) : new([], error);
    }
}
