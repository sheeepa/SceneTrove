using System.Text.Json;
using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class CoreClient : IReferences
{
    public async Task<PictureReference> PrepareImageAsync(Asset? source,byte[]? external,string mode,string modifier,CancellationToken ct)
    {
        if((source==null)==(external==null) || external is { Length:0 or >8*1024*1024 })
            throw new ArgumentException(TextOf("需要一张库内预览或本机图片。"));
        var metadata=JsonSerializer.SerializeToUtf8Bytes(new {assetId=source?.AssetId, rev=source?.Rev,mode,modifier},json);
        if(metadata.Length>=4096)throw new ArgumentException(TextOf("请缩短修改要求。"));
        byte[] frame=new byte[metadata.Length+1+(external?.Length??0)];
        metadata.CopyTo(frame,0);
        frame[metadata.Length]=10;
        external?.CopyTo(frame,metadata.Length+1);
        try{return await Send<PictureReference>("search/references",ct,method:HttpMethod.Post,frame:frame);}
        finally{Array.Clear(frame);}
    }
    public Task<ReleaseReference> ReleaseImageAsync(string token,CancellationToken ct) =>
        Send<ReleaseReference>("search/references/"+Uri.EscapeDataString(token),ct,method:HttpMethod.Delete);
}

public sealed partial class CoreHost : IReferences
{
    public Task<PictureReference> PrepareImageAsync(Asset? source,byte[]? external,string mode,string modifier,CancellationToken ct)=>
        Client.PrepareImageAsync(source,external,mode,modifier,ct);
    public Task<ReleaseReference> ReleaseImageAsync(string token,CancellationToken ct)=>Client.ReleaseImageAsync(token,ct);
}
