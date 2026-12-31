using System.Buffers.Binary;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Adapters.Formats;

public sealed class SourcePixelReader(string executable,string digest) : ISourcePixels
{
    readonly FormatWorker process=new(executable,digest);
    public Task<DecodedPixels> ReadAsync(string format,byte[] input,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(format is not ("TGA" or "HDR" or "EXR") || input.Length==0) throw new ReadFailure("unsupported_texture");
        if(input.Length>FormatInputs.FileLimit) throw new ReadFailure("texture_budget");
        return process.RunAsync(async(pipe,token)=>
        {
            string key="selected."+format.ToLowerInvariant();
            await pipe.SendAsync(new {v=FormatPipe.Version,token=pipe.Token,op="source-pixels",key},input,token).ConfigureAwait(false);
            var (reply,data)=await pipe.ReceiveAsync(false,token,pixels:true).ConfigureAwait(false);
            if(reply.Op=="failure") throw new ReadFailure(reply.Code switch
            {
                "budget"=>"texture_budget", "unsupported_file"=>"unsupported_texture", _=>"invalid_preview"
            });
            if (reply is not {Op:"pixels",Pixels:{} p} || reply.Owner!=key || p.Width is <1 or >16384 ||
                p.Height is <1 or >16384 || (long)p.Width*p.Height>6*1024*1024 ||
                !(format switch
                {
                    "TGA"=>p is {Depth:8,Space:"unknown",Layout:"rgba8"},
                    "HDR"=>p is {Depth:32,Space:"linear",Alpha:false,Layout:"rgb32f"},
                    "EXR"=>p is {Depth:16 or 32,Space:"linear"} && p.Layout==(p.Alpha?"rgba32f":"rgb32f"),
                    _=>false
                })) throw new ReadFailure("invalid_format_response");
            int stride=p.Layout=="rgba8"?4:p.Alpha?16:12;
            if(data.Length!=(long)p.Width*p.Height*stride || data.Length+16L*p.Height>47L<<20)
                throw new ReadFailure("invalid_format_response");
            if(stride>4)
                for(int offset=0;offset<data.Length;offset+=4)
                {
                    if ((offset&65535)==0) token.ThrowIfCancellationRequested();
                    if(!float.IsFinite(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset))))
                        throw new ReadFailure("invalid_format_response");
                }
            return new DecodedPixels(p,data);
        },ct);
    }
}
