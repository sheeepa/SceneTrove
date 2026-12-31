using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharpGLTF.Schema2;

namespace SceneTrove.SceneWorker;

internal sealed class CatalogFailure(string code):Exception(code);
internal sealed record Label(string Role,string LabelText)
{
    public object Wire=>new {role=Role,label=LabelText};
}

internal sealed record CatalogFacts(string Status,string Format,string Kind,string Version,string Unit,
    string Basis,int?[] XyzMm,double[]? Raw,uint? Triangles,uint? Instances,uint? Slots,uint? Lods,
    object[] Parts,object? Unreal,string PreviewReason)
{
    public int? Width=>null;
    public int? Height=>null;
    public int? Depth=>null;
    public bool? Alpha=>null;
    public string Space=>"";
}

internal sealed partial class Program
{
    readonly List<Label> labels=[];
    readonly HashSet<string> absent=new(StringComparer.Ordinal);
    string status="ready";
    readonly double[] low=[double.PositiveInfinity,double.PositiveInfinity,double.PositiveInfinity];
    readonly double[] high=[double.NegativeInfinity,double.NegativeInfinity,double.NegativeInfinity];
    void Label(string role,string? value)
    {
        if(labels.Count>=2048 || value?.Length>512 || value?.Any(char.IsControl)==true)
            throw new CatalogFailure("budget");
        labels.Add(new(role,value??""));
    }

    (string State,byte[] Bytes) Response()
    {
        var (message,bytes)=Read();
        if(message.GetProperty("v").GetInt32()!=2 || message.GetProperty("token").GetString()!=token ||
            message.GetProperty("seq").GetInt32()!=sequence)throw new CatalogFailure("protocol");
        return (message.GetProperty("op").GetString()??"",bytes);
    }

    byte[] Fetch(string name,string role,string owner)
    {
        if(!Safe(name) || !Safe(owner) || name==key)throw new CatalogFailure("blockedReference");
        if(payloads.TryGetValue(name,out var prior))return prior;
        if(absent.Contains(name))return [];
        if(sequence>=128)throw new CatalogFailure("budget");
        Write("companion",[],name,role,ownerKey:owner);
        var (state,bytes)=Response();
        if(state=="ready")
        {
            payloads.Add(name,bytes);
            return bytes;
        }
        if(state=="missing")
        {
            absent.Add(name);
            status=role switch {"material"=>"missingMaterial","buffer"=>"missingBuffer",_=>"missingTexture"};
            return [];
        }
        throw new CatalogFailure(state=="budget"?"budget":"blockedReference");
    }

    void Catalog(JsonElement head,byte[] bytes)
    {
        long total=head.GetProperty("bytes").GetInt64();
        bool preview=head.GetProperty("preview").GetBoolean(),viewport=head.GetProperty("viewport").GetBoolean();
        var format=Path.GetExtension(key).ToLowerInvariant() switch
        {
            ".uasset" or ".umap"=>"ue",".obj"=>"OBJ",".fbx"=>"FBX",".gltf"=>"glTF",".glb"=>"GLB",
            _=>throw new CatalogFailure("unsupportedFormat")
        };
        if(total<=0 || (total<=MaxFile?bytes.Length!=total:bytes.Length!=0 || format!="ue"))
            throw new CatalogFailure("invalidInput");
        if(format=="ue")
        {
            byte[] Range(long start,int count)
            {
                if(start<0 || count<0 || count>8<<20 || start>total-count)throw new InvalidDataException();
                if(bytes.Length>0)return bytes.AsSpan((int)start,count).ToArray();
                Write("range",[],offset:start,count:count);
                var (state,part)=Response();
                if(state!="ready" || part.Length!=count)throw new CatalogFailure("protocol");
                return part;
            }
            var (facts,picture)=new UnrealTables(total,Range,key).Inspect(preview);
            Write("catalog",picture?.Bytes??[],pixels:picture?.Layout,facts:facts);
            return;
        }
        var (buffer,evidence,version,scale,basis)=ReadModel(format,bytes);
        uint faces=BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(12));
        uint slots=checked((uint)labels.Count(x=>x.Role=="material"));
        var raw=evidence.Bounds.Select(f=>(double)f).ToArray();
        if(raw.Any(v=>!double.IsFinite(v)||v<0))throw new InvalidDataException();
        if(format=="OBJ")
        {
            // Preserve authored precision for the evidence column when the reader's
            // used bounds agree. Unreferenced points must never extend the reported box.
            double[] extent=[high[0]-low[0],high[2]-low[2],high[1]-low[1]];
            if(extent.Zip(raw).All(x=>double.IsFinite(x.First) &&
                Math.Abs(x.First-x.Second)<=Math.Max(1e-9,Math.Abs(x.Second)*1e-6)))raw=extent;
        }
        int?[] mm=[null,null,null];
        if(scale!=null)
        {
            for(int i=0;i<3;i++)
            {
                double measured=raw[i]*scale.Value;
                if(measured>=.5 && measured<=int.MaxValue)mm[i]=(int)Math.Round(measured,MidpointRounding.AwayFromZero);
            }
        }
        else Label("rawSize",FormattableString.Invariant($"{raw[0]:F5} × {raw[1]:F5} × {raw[2]:F5}"));
        string unit=format is "GLB" or "glTF"?"m":scale is {} n?FormattableString.Invariant($"{n:G12} mm/u"):"";
        var summary=new CatalogFacts(status,format,"model",version,unit,basis,mm,scale==null?raw:null,
            faces,(uint)evidence.Instances,slots,null,labels.Select(l=>l.Wire).ToArray(),null,
            preview?"simplified":"notRequested");
        Write("catalog",preview||viewport?buffer:[],facts:summary,mesh:format is "OBJ" or "FBX"?evidence:null);
    }

    (byte[],MeshEvidence,string,double?,string) ReadModel(string format,byte[] data)
    {
        if(format is "GLB" or "glTF")
        {
            var scene=ReadGltf(data,format=="GLB");
            var bytes=SceneData.Build(scene,out var evidence);
            return (bytes,evidence,"2.0",1000,"Y+ → Z+");
        }
        string version="",basis="Y+ → Z+";
        double? unit=null;
        var objects=new List<Label>();
        var bindings=new Dictionary<string,List<string>>(StringComparer.Ordinal);
        if(format=="OBJ")ReadDependencies(data,objects,bindings);
        else (version,unit,basis)=FbxSettings.Read(data,objects);
        var input=new SceneInput(key,data,Fetch);
        byte[] output;
        MeshEvidence proof;
        try{(output,proof)=SceneData.Import(input,inspection:true);}
        catch(Prowl.Clay.ImportException e) when(e.Message.Contains("own ancestor",StringComparison.Ordinal))
        {throw new CatalogFailure("invalidHierarchy");}
        catch(Prowl.Clay.ImportException){throw new CatalogFailure(format=="FBX"?"badFbx":"unsupportedGeometry");}
        int index=0;
        foreach(var name in proof.Materials)
        {
            ++index;
            if(input.Unassigned || bindings.Count==0 && format=="OBJ" && name=="default")continue;
            Label("material",name);
            if((format=="OBJ"?bindings:input.Bindings).TryGetValue(name,out var roles))
                foreach(var role in roles)Label(role,$"{index} → {role}");
        }
        foreach(var item in objects)Label(item.Role,item.LabelText);
        // An importer may split a mesh into one draw node per material. Only
        // declarations in the authored document count as asset instances.
        int nodes=objects.Count(l=>l.Role is "node" or "object");
        if(format=="FBX" && nodes==0)
        {
            foreach(string name in input.Nodes)Label("node",name);
            nodes=proof.Instances;
        }
        return (output,proof with {Instances=Math.Max(1,nodes)},version,unit,basis);
    }

    // Resolve the owner and original role before handing the bounded streams to Clay.
    // Geometry, transforms, MTL values and triangulation belong to the importer.
    static IEnumerable<(string Verb,string Value)> Statements(byte[] data)
    {
        using var lines=new StreamReader(new MemoryStream(data,false),new UTF8Encoding(false,true));
        while(lines.ReadLine() is {} line)
        {
            if(line.Length>65536)throw new CatalogFailure("budget");
            int comment=line.IndexOf('#');
            var text=(comment>=0?line[..comment]:line).Trim();
            int split=text.IndexOfAny([' ','\t']);
            if(split>=0)yield return (text[..split],text[(split+1)..].Trim());
            else if(text.Length>0)yield return (text,"");
        }
    }

    void ReadDependencies(byte[] data,List<Label> objects,Dictionary<string,List<string>> bindings)
    {
        int declarations=0;
        foreach(var (verb,value) in Statements(data))
        {
            if(verb=="v")
            {
                var point=value.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries);
                if(point.Length<3)throw new CatalogFailure("unsupportedGeometry");
                for(int i=0;i<3;i++)
                {
                    if(!double.TryParse(point[i],System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,out var x) || !double.IsFinite(x))
                        throw new InvalidDataException();
                    low[i]=Math.Min(x,low[i]);high[i]=Math.Max(x,high[i]);
                }
                continue;
            }
            if(verb is "call" or "csh" or "curv" or "surf" or "l" or "p")throw new CatalogFailure("unsupportedGeometry");
            if(verb is "o" or "g" && value.Length>0)
            {
                if(objects.Count>=2048)throw new CatalogFailure("budget");
                objects.Add(new(verb=="o"?"object":"group",value));
            }
            if(verb=="f")
            {
                // OBJ indices are one-based, including the optional normal and UV indices.
                foreach(string face in value.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries))
                    if(face.Split('/').Any(field=>field.Length>0 && int.TryParse(field,out var index) && index==0))
                        throw new CatalogFailure("badIndex");
            }
            if(verb=="usemtl" && !bindings.ContainsKey(value) && status=="ready")status="missingMaterial";
            if(verb!="mtllib")continue;
            if(++declarations>128)throw new CatalogFailure("budget");
            string mtl=SceneInput.ResolveKey(key,value);
            if(!mtl.EndsWith(".mtl",StringComparison.OrdinalIgnoreCase))throw new CatalogFailure("blockedReference");
            string? current=null;
            foreach(var (tag,arg) in Statements(Fetch(mtl,"material",key)))
            {
                if(tag=="newmtl")
                {
                    if(bindings.Count>=128)throw new CatalogFailure("budget");
                    bindings.TryAdd(arg,[]);
                    current=arg;
                }
                var role=tag switch
                {
                    "map_Kd"=>"baseColor","map_Ks"=>"specular","map_Ka"=>"occlusion","map_Pr"=>"roughness",
                    "map_Pm"=>"metallic","map_Ke"=>"emissive","map_D" or "map_d"=>"opacity",
                    "bump" or "map_bump" or "map_Bump" or "norm"=>"normal","disp"=>"height",_=>null
                };
                if(role==null)continue;
                if(current==null || bindings[current].Count>=128)throw new CatalogFailure("badMaterial");
                // Options precede a file name. The resolver still checks every request from the importer.
                string leaf=arg.StartsWith('-')?arg.Split([' ','\t'],StringSplitOptions.RemoveEmptyEntries).Last():arg;
                string image=SceneInput.ResolveKey(mtl,leaf);
                Fetch(image,role,mtl);
                bindings[current].Add(role);
            }
        }
    }

    ModelRoot ReadGltf(byte[] bytes,bool packed)
    {
        ReadOnlyMemory<byte> json=bytes;
        if(packed)
        {
            uint U(int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));
            if(bytes.Length<20 || U(0)!=0x46546c67 || U(4)!=2 || U(8)!=bytes.Length ||
               U(16)!=0x4e4f534a || U(12)>bytes.Length-20)throw new CatalogFailure("badContainer");
            json=json.Slice(20,(int)U(12));
        }
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=64,AllowDuplicateProperties=false});
        var root=doc.RootElement;
        JsonElement[] List(string k,int max)
        {
            if(!root.TryGetProperty(k,out var array))return [];
            if(array.GetArrayLength()>max)throw new OverflowException();
            return array.EnumerateArray().ToArray();
        }
        var buffers=List("buffers",128);
        var images=List("images",128);
        var textures=List("textures",256);
        var materials=List("materials",128);
        string[] roles=Enumerable.Repeat("image",images.Length).ToArray();
        for(int i=0;i<materials.Length;i++)
        {
            var m=materials[i];
            Label("material",m.TryGetProperty("name",out var name)?name.GetString():"#"+(i+1));
            m.TryGetProperty("pbrMetallicRoughness",out var pbr);
            void Use(JsonElement record,string property,string role)
            {
                if(record.ValueKind!=JsonValueKind.Object || !record.TryGetProperty(property,out var link))return;
                int slot=link.GetProperty("index").GetInt32();
                int image=textures[slot].GetProperty("source").GetInt32();
                Label(role,$"{i+1} → {slot+1}");
                if(roles[image]!="baseColor")roles[image]=role;
            }
            Use(pbr,"metallicRoughnessTexture","metalRough");
            Use(m,"normalTexture","normal");Use(m,"occlusionTexture","occlusion");
            Use(m,"emissiveTexture","emissive");Use(pbr,"baseColorTexture","baseColor");
        }
        void Bind(JsonElement item,string role)
        {
            if(!item.TryGetProperty("uri",out var u))return;
            string uri=u.GetString()??"";
            if(uri.StartsWith("data:",StringComparison.Ordinal))return;
            string name=SceneInput.ResolveKey(key,uri);
            Fetch(name,role,key);
        }
        foreach(var b in buffers)Bind(b,"buffer");
        bool missingBuffer=absent.Count!=0;
        for(int i=0;i<images.Length;i++)Bind(images[i],roles[i]);
        if(missingBuffer)throw new CatalogFailure("missingBuffer");
        if(absent.Count!=0)
        {
            // Keep all missing edges. Inspect geometry without inventing replacement
            // textures, leaving the original data and material indices untouched.
            var tree=JsonNode.Parse(json.Span)!.AsObject();
            tree.Remove("images");tree.Remove("textures");tree.Remove("samplers");
            if(tree["materials"] is JsonArray mats)
                for(int i=0;i<mats.Count;i++)mats[i]=new JsonObject { ["name"]=mats[i]?["name"]?.GetValue<string>() };
            if(packed && tree["buffers"] is JsonArray {Count:>0} set && set[0]?["uri"]==null)
            {
                int chunk=20+json.Length;
                if(bytes.Length-chunk<8 || BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(chunk+4))!=0x004e4942 ||
                   BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(chunk))!=bytes.Length-chunk-8)
                    throw new CatalogFailure("badContainer");
                string local=Guid.NewGuid().ToString("N")+".bin";
                set[0]!["uri"]=local;
                payloads.Add(SceneInput.ResolveKey(key,local),bytes[(chunk+8)..]);
            }
            bytes=JsonSerializer.SerializeToUtf8Bytes(tree);
        }
        if(!root.TryGetProperty("scene",out _) && status=="ready")status="implicitScene";
        var context=ReadContext.Create(Resolve);
        var model=context.ReadSchema2(new MemoryStream(bytes,false));
        var scene=model.DefaultScene??throw new CatalogFailure("missingScene");
        Label("scene",scene.Name??"#"+(scene.LogicalIndex+1));
        foreach(var n in Node.Flatten(scene).Where(n=>n.Mesh!=null))
            Label("node",n.Name??n.Mesh.Name??"#"+(n.LogicalIndex+1));
        return model;
    }
}
