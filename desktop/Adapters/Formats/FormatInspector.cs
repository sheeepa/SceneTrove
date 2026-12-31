using SceneTrove.Adapters.Textures;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Preview.Domain;
using static SceneTrove.Adapters.Formats.FormatInputs;

namespace SceneTrove.Adapters.Formats;

// Catalogue, viewport and source pixels share the same verified managed process image.
public sealed class FormatInspector : IFormatInspector, IFormatChannels, IViewportReader
{
    readonly FormatWorker worker;
    readonly IImageInspector decoder;
    readonly SemaphoreSlim composing=new(1,1);
    public ISourcePixels Pixels {get;}
    public FormatInspector(string executable,string expectedSha256)
    {
        worker=new(executable,expectedSha256);
        Pixels=new SourcePixelReader(executable,expectedSha256);
        decoder=new ImageInspector(Pixels);
    }

    public string? ExpectedReader(string key)=>Format(key) switch
    {
        "ue"=>"package.net1",
        var f when decoder.Supports(f)=>"image.v2",
        _=>null
    };

    public async Task<ViewportResult> ReadMeshAsync(FormatFile file,IFormatInputs inputs,CancellationToken ct)
    {
        Check(file);
        var type=Format(file.Key);
        if(file.Bytes is <=0 or >FileLimit || type is not ("OBJ" or "FBX" or "GLB" or "glTF"))
            throw new ReadFailure("unsupported_file");
        var result=await CatalogAsync(new(file,false),inputs,type,true,ct).ConfigureAwait(false);
        return new(result.Mesh??throw new ReadFailure("unsupported_file"),result.Facts.References);
    }

    public async Task<FormatObservation> InspectAsync(FormatRequest request,IFormatInputs inputs,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if(request==null || inputs==null)throw new ReadFailure("invalid_input");
        var file=request.Primary;
        Check(file);
        string format=Format(file.Key);
        if(format is "" or "MTL" or "BIN" || file.Bytes==0 || file.Bytes>FileLimit && format!="ue")
            return FormatResults.Missing(format,format switch
            {
                ""=>"unsupportedFormat","MTL" or "BIN"=>"companionOnly",_=>file.Bytes==0?"invalidInput":"budget"
            },[]);
        if(decoder.Supports(format))return await ImageAsync(request,inputs,format,ct).ConfigureAwait(false);
        return (await CatalogAsync(request,inputs,format,false,ct).ConfigureAwait(false)).Facts;
    }

    Task<(FormatObservation Facts,byte[]? Mesh)> CatalogAsync(FormatRequest request,IFormatInputs inputs,
        string format,bool viewport,CancellationToken ct) =>
        worker.RunAsync<(FormatObservation,byte[]?)>(async(pipe,token)=>
        {
            var file=request.Primary;
            PackageRanges? ranges=null;
            byte[] data=[];
            if(file.Bytes>FileLimit)
            {
                ranges=new(file,inputs);
                await ranges.VerifyAsync(token).ConfigureAwait(false);
            }
            else data=await VerifiedAsync(inputs,file,token).ConfigureAwait(false);
            await pipe.SendAsync(new {v=FormatPipe.Version,token=pipe.Token,op="catalog",file.Key,file.Bytes,
                request.Preview,viewport},data,token).ConfigureAwait(false);
            var companions=new CompanionReads(file,inputs);
            while(true)
            {
                var (reply,body)=await pipe.ReceiveAsync(true,token).ConfigureAwait(false);
                if(reply.Op=="range" && ranges!=null && reply.Offset is long offset && reply.Count is int count)
                {
                    var part=await ranges.RangeAsync(offset,count,token).ConfigureAwait(false);
                    await pipe.ReplyAsync("ready",part,token).ConfigureAwait(false);
                    continue;
                }
                if(reply.Op=="companion" && format is "OBJ" or "FBX" or "GLB" or "glTF")
                {
                    await companions.AnswerAsync(pipe,reply,token).ConfigureAwait(false);
                    continue;
                }
                var dependencies=await companions.FinishAsync(token).ConfigureAwait(false);
                if(reply.Op=="failure")return (FormatResults.Missing(format,FormatResults.Code(reply.Code),dependencies),null);
                if(reply.Op!="catalog" || reply.Facts==null || reply.Owner!=file.Key)
                    throw new ReadFailure("invalid_format_response");
                var facts=FormatResults.Report(reply.Facts,format,request.Preview,[],dependencies);
                if(format=="ue")
                {
                    var png=reply.Pixels==null && body.Length==0?null:
                        request.Preview && reply.Pixels is {} layout?ImageInspector.Embedded(layout,body,token):
                        throw new ReadFailure("invalid_format_response");
                    if(png!=null)FormatResults.VerifyPng(png);
                    return (facts with {PreviewPng=png,Reader="package.net1"},null);
                }
                if(!request.Preview && !viewport && body.Length==0)return (facts,null);
                if(facts.Triangles is not (>0 and <=500000) || facts.Slots is not (>=0 and <=128))
                    throw new ReadFailure("invalid_format_response");
                var material=MaterialReader.Decode(body,(int)facts.Triangles.Value,
                    Math.Max(1,(int)facts.Slots.Value),token) with {Evidence=reply.Mesh};
                if(reply.Mesh is {} e && (e.Reader!="clay.4" || e.Materials.Length!=material.Materials.Count ||
                    e.FlatColors.Any(i=>i<0 || i>=e.Materials.Length) || e.Bounds.Length!=3 ||
                    !e.Materials.SequenceEqual(facts.Parts.Where(p=>p.Role=="material").Select(p=>p.Label)) && facts.Slots!=0))
                    throw new ReadFailure("invalid_format_response");
                var bytes=MaterialReader.InspectionMesh(material,token);
                if(viewport)return (facts,bytes);
                var mesh=new StaticMesh(bytes,token);
                try
                {
                    var image=InspectionPass.Render(mesh,new(28,18,1,0,0,InspectionPass.Pass.Material,InspectionPass.Rig.Studio,-1),384,384,token);
                    if(image.Visible<20)return (facts with {PreviewReason="no_preview"},null);
                    return (facts with {PreviewPng=ModelArtwork.Encode(image.Bgra,384),
                        PreviewReason=mesh.Maps>0?"rendered":"simplified"},null);
                }
                catch(ReadFailure issue) when(issue.Code is "no_preview" or "render_budget")
                {
                    return (facts with {PreviewReason=issue.Code},null);
                }
            }
        },ct);

    async Task<FormatObservation> ImageAsync(FormatRequest request,IFormatInputs inputs,string format,CancellationToken ct)
    {
        var data=await VerifiedAsync(inputs,request.Primary,ct).ConfigureAwait(false);
        try
        {
            var result=await decoder.InspectAsync(request,format,data,ct).ConfigureAwait(false);
            if (result.PreviewPng!=null) FormatResults.VerifyPng(result.PreviewPng);
            return result;
        }
        catch (ReadFailure e) when(e.Code is "invalid_preview" or "texture_budget" or "unsupported_texture" or
            "unsupported_file" or "invalid_input" or "format_worker_failed" or "invalid_format_response")
        {
            return FormatResults.Missing(format,e.Code,[]) with {Reader="image.v2"};
        }
    }

    public async Task<FormatChannelOutput> ComposeAsync(FormatChannelRequest request, IFormatInputs inputs, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request == null || inputs == null || request.Inputs is not { Length: >= 1 and <= 4 } ||
            request.Channels is not { Length: 4 } || request.MaxEdge is < 1 or > 16384 ||
            request.Layout is not ("ORM" or "RMA" or "MRA")) throw new ReadFailure("invalid_input");
        FormatFile[] sources = [.. request.Inputs];
        FormatChannel[] channels = [.. request.Channels];
        if (!request.LinearConfirmed) throw new ReadFailure("confirmLinear");
        if (channels.Any(c => c == null || c.Mode is not ("zero" or "one" or "drop" or "read")))
            throw new ReadFailure("invalid_input");
        foreach (var file in sources)
        {
            Check(file);
            if (file.Bytes is <= 0 or > FileLimit || Format(file.Key) is not ("PNG" or "JPEG" or "TGA" or "EXR" or "HDR"))
                throw new ReadFailure("invalid_input");
        }
        if (sources.Sum(s => s.Bytes) > (128L << 20) || sources.DistinctBy(s => s.Key).Count() != sources.Length)
            throw new ReadFailure("invalid_input");
        await composing.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var plan=request with {Inputs=sources,Channels=channels};
            var result=await ChannelComposer.ComposeAsync(plan,(file,t)=>VerifiedAsync(inputs,file,t),Pixels,ct)
                .ConfigureAwait(false);
            FormatResults.VerifyPng(result.BeforePng);
            FormatResults.VerifyPng(result.AfterPng);
            return result;
        }
        finally{composing.Release();}
    }
}
