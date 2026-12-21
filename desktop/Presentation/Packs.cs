using Shijing.Contracts;

namespace Shijing.Presentation;
public sealed partial class Workspace
{
    IPacks Packs=>Local && client is IPacks service? service:throw new InvalidOperationException();
    public async Task<PackList> ReadPacksAsync()
    {
        var generation=sessionEpoch;
        var list=await Packs.PacksAsync(lifetime.Token);
        if(generation!=sessionEpoch || Page?.ScopeEpoch!=list.ScopeEpoch)throw new OperationCanceledException();
        return list;
    }
    public async Task<Cover> ReadCoverAsync(PackList snapshot,Pack item,CancellationToken cancellation)
    {
        var generation=sessionEpoch;
        using var combined=CancellationTokenSource.CreateLinkedTokenSource(cancellation,lifetime.Token);
        var picture=await Packs.CoverAsync(snapshot,item,combined.Token);
        if(generation!=sessionEpoch || Page?.ScopeEpoch!=snapshot.ScopeEpoch)throw new OperationCanceledException();
        return picture;
    }
    public async Task PinCoverAsync(Pack entry,Asset? asset)
    {
        if(asset!=null && entry.SourceId!=asset.SourceId)throw new InvalidDataException();
        await Packs.PinAsync(entry,asset,Guid.NewGuid().ToString("N"),lifetime.Token);
        await PollAsync();
        Notify(asset==null?TextOf("已恢复自动封面。"):TextOf("已固定包封面，原件仍保留在原位。"));
    }
    public async Task OpenPackAsync(string id,bool project)
    {
        if(!Local)return;
        AtPackList=true;
        await SearchAsync(new Search("",[id]),project:project);
        await LoadTreeAsync();
    }
}
