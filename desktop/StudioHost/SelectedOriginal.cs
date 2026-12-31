using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class FileTransfer
{
    // The same pinned root, file identity and change-time checks as desktop retrieval.
    // The approval covers one verified revision. Do not re-hash an entire large file for each block.
    internal void CheckOriginal(DeliverySource selected,CatalogStamp stamp,string approved)
    {
        var view=session.Catalog.Snapshot();
        if(view.Stamp!=stamp || ArchivePreflight.Permission(session,selected.Item)!=selected.Permission)
            throw new ReadFailure("not_available");
        var item=Original(view,selected.Item,false,false);
        if(item.Member.Sha256!=selected.Digest || item.Member.Bytes!=selected.Bytes ||
            Path.Combine(item.Root,item.Key.Replace('/',Path.DirectorySeparatorChar))!=approved)
            throw new ReadFailure("source_changed");
    }

    internal async Task<OriginalResponse> ReadOriginalAsync(DeliverySource selected,CatalogStamp stamp,string approved,
        bool pathOnly,int? part,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        CheckOriginal(selected,stamp,approved);
        var input=Original(session.Catalog.Snapshot(),selected.Item,false,false);
        using var folder=Pin(input.Root,input.RootId);
        await using var file=Open(input,folder);
        if(file.Name!=approved || file.Length!=selected.Bytes)throw new ReadFailure("source_changed");
        if(pathOnly)
        {
            if(part!=null)throw new ReadFailure("invalid_input");
            return new(file.Length,selected.Digest,file.Name,null,null,null);
        }
        int number=part??1;
        const int block=OriginalResponse.BlockSize;
        if(number<1 || (number-1L)*block>=file.Length)throw new ReadFailure("invalid_input");
        long start=(number-1L)*block;
        file.Position=start;
        var payload=new byte[(int)Math.Min(file.Length-start,block)];
        await file.ReadExactlyAsync(payload,ct);
        if(FileIdentity.Inspect(file.SafeFileHandle,file.Name,false)!=input.Identity)
            throw new ReadFailure("source_changed");
        return new(file.Length,selected.Digest,null,payload,number,file.Position<file.Length?number+1:null);
    }
}

internal sealed partial class ProjectDelivery
{
    public async Task<HostOffer> PrepareOriginalAsync(AssetReference[] selected,bool pathOnly,string client,CancellationToken ct)
    {
        if(selected is not {Length:1} || string.IsNullOrWhiteSpace(client) || owner.Transfer is not FileTransfer transfer)
            throw Unavailable();
        var source=await inputs.ReadAsync(selected.ToArray(),false,ct);
        var item=source.Inputs.Single(i=>i.Item==source.Selected[0]);
        if(item.Purpose!="object" || item.Permission.Length!=64 || item.Blockers.Contains("copy_not_approved") ||
            item.Digest.Length!=64 || item.Bytes is <1 or > (30L<<30))throw new ReadFailure("copy_not_approved");
        using var original=await transfer.OriginalsAsync(source.Selected,false,ct);
        string path=original.Names.Single();
        transfer.CheckOriginal(item,source.Stamp,path);
        string ticket=Token();
        string action=pathOnly?"path":"bytes";
        var preview=new HostOffer(ticket,action,path,[item.Name],item.Bytes);

        void Current()
        {
            lock(sync)
            {
                if(closed || !hostOffers.TryGetValue(ticket,out var offer) || offer.Client!=client ||
                    offer.Expires<=Environment.TickCount64 || offer.File?.Action!=action)throw Unavailable();
            }
            transfer.CheckOriginal(item,source.Stamp,path);
        }
        async Task<OriginalResponse> Read(int? part,CancellationToken token)
        {
            await prepare.WaitAsync(token);
            try
            {
                Current();
                var result=await transfer.ReadOriginalAsync(item,source.Stamp,path,pathOnly,part,token);
                token.ThrowIfCancellationRequested();
                Current();
                return result;
            }
            finally {prepare.Release();}
        }
        return Remember(preview,client,source,_=>throw Unavailable(),new(action,Read,Current));
    }
}
