using System.Buffers.Binary;
using System.Text.Json;
using SharpGLTF.Schema2;

namespace SceneTrove.SceneWorker;

// No filesystem, network, database or engine endpoints. The parent supplies the
// primary bytes and may deny any companion. Process one document, then exit.
internal sealed partial class Program
{
    const int MaxFile=48<<20;
    readonly Stream input=Console.OpenStandardInput();
    readonly Stream output=Console.OpenStandardOutput();
    readonly Dictionary<string,byte[]> payloads=new(StringComparer.Ordinal);
    int sequence,remaining=96<<20;
    string token="",key="";

    static int Main()
    {
        var pipe=new Program();
        try
        {
            var (head,bytes)=pipe.Read();
            pipe.token=head.GetProperty("token").GetString()??"";
            pipe.key=head.GetProperty("key").GetString()??"";
            if (head.GetProperty("v").GetInt32()!=2 || !Guid.TryParseExact(pipe.token,"N",out _) ||
                !Safe(pipe.key) || !head.TryGetProperty("op",out var command)) return 2;
            try
            {
                if(command.GetString()=="catalog")
                {
                    pipe.Catalog(head,bytes);
                    return 0;
                }
                if (command.GetString()=="source-pixels")
                {
                    var result=SourcePixels.Decode(pipe.key,bytes);
                    pipe.Write("pixels",result.Bytes,pixels:result.Layout);
                    return 0;
                }
                if(command.GetString()=="static-import")
                {
                    var source=new SceneInput(pipe.key,bytes,pipe.Request);
                    var sceneData=SceneData.Import(source);
                    pipe.Write("viewport",sceneData.Bytes,mesh:sceneData.Facts);
                    return 0;
                }
                if(command.GetString()!="static-gltf" || !pipe.key.EndsWith(".gltf",StringComparison.OrdinalIgnoreCase) &&
                    !pipe.key.EndsWith(".glb",StringComparison.OrdinalIgnoreCase)) return 2;
                var context=ReadContext.Create(pipe.Resolve);
                using var primary=new MemoryStream(bytes,false);
                var model=context.ReadSchema2(primary);
                var scene=SceneData.Build(model);
                pipe.Write("viewport",scene);
            }
            catch(Exception e) when(e is not OutOfMemoryException)
            {
                pipe.Write("failure",[],code:e is CatalogFailure refusal?refusal.Message:
                    e is NotSupportedException?"unsupported_file":
                    e is OverflowException?"budget":"invalid_input");
            }
            return 0;
        }
        catch(Exception){return 1;}
    }

    internal static bool Safe(string path)=>path.Length is >0 and <=4096 &&
        !path.Any(c=>char.IsControl(c) || c is ':' or '\\' or '?' or '#' or '%' or '|' or '*') &&
        path.Split('/').All(part=>part is not ("" or "." or "..") && !part.EndsWith(' ') && !part.EndsWith('.'));

    ArraySegment<byte> Resolve(string relative)
    {
        var name=SceneInput.ResolveKey(key,relative);
        if (!Safe(name)) throw new InvalidDataException();
        if (payloads.TryGetValue(name,out var prior)) return new(prior);
        if (payloads.Count>=128) throw new OverflowException();
        var role=name[(name.LastIndexOf('.')+1)..].ToLowerInvariant() switch
        {
            "bin"=>"buffer","jpg" or "png" or "jpeg"=>"image",_=>throw new NotSupportedException()
        };
        return new(Request(name,role,key));
    }

    byte[] Request(string name,string role,string owner)
    {
        if (!Safe(name) || !Safe(owner) || sequence>=128 || name==key) throw new InvalidDataException();
        if(payloads.TryGetValue(name,out var prior)) return prior;
        Write("companion",[],name,role,ownerKey:owner);
        var (reply,data)=Read();
        if (reply.GetProperty("op").GetString()!="ready" || reply.GetProperty("v").GetInt32()!=2 ||
            reply.GetProperty("token").GetString()!=token || reply.GetProperty("seq").GetInt32()!=sequence)
            throw new InvalidDataException();
        payloads.Add(name,data);
        return data;
    }

    (JsonElement,byte[]) Read()
    {
        Span<byte> header=stackalloc byte[8];
        input.ReadExactly(header);
        int size=BinaryPrimitives.ReadInt32LittleEndian(header);
        int n=BinaryPrimitives.ReadInt32LittleEndian(header[4..]);
        if(size is <1 or >32768 || n is <0 or >MaxFile || (remaining-=n)<0) throw new OverflowException();
        byte[] raw=new byte[size];
        input.ReadExactly(raw);
        using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=6,AllowDuplicateProperties=false});
        byte[] data=new byte[n];
        input.ReadExactly(data);
        return (doc.RootElement.Clone(),data);
    }

    void Write(string op,byte[] data,string? part=null,string? role=null,string? code=null,PixelLayout? pixels=null,string? ownerKey=null,MeshEvidence? mesh=null,object? facts=null,long? offset=null,int? count=null)
    {
        var raw=JsonSerializer.SerializeToUtf8Bytes(new {v=2,token,seq=++sequence,op,key=part,owner=ownerKey??key,role,code,pixels,mesh,facts,offset,count},
            new JsonSerializerOptions { PropertyNamingPolicy=JsonNamingPolicy.CamelCase });
        if(raw.Length>4<<20 || data.Length>MaxFile || sequence>256)throw new OverflowException();
        Span<byte> header=stackalloc byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header,raw.Length);
        BinaryPrimitives.WriteInt32LittleEndian(header[4..],data.Length);
        output.Write(header);output.Write(raw);output.Write(data);output.Flush();
    }
}
