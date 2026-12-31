using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using static SceneTrove.Adapters.Formats.FormatInputs;

namespace SceneTrove.Adapters.Formats;

public sealed class MaterialReader(string executable,string digest)
{
    readonly FormatWorker process=new(executable,digest);

    public Task<MaterialView> ReadAsync(FormatFile primary,IFormatInputs grant,FormatDependency[] expected,
        int triangles,int slots,CancellationToken ct)
    {
        Check(primary);
        bool imported=Format(primary.Key) is "OBJ" or "FBX";
        if (Format(primary.Key) is not ("glTF" or "GLB" or "OBJ" or "FBX") || primary.Bytes is <=0 or >FileLimit ||
            triangles is <=0 or >500000 || slots is <=0 or >128 || expected.Any(d=>!d.Available))
            throw new ReadFailure("unsupported_file");

        return process.RunAsync(async(pipe,token)=>
        {
            var content=await VerifiedAsync(grant,primary,token);
            await pipe.SendAsync(new {v=FormatPipe.Version,token=pipe.Token,op=imported?"static-import":"static-gltf",primary.Key},content,token);
            var companions=new CompanionReads(primary,grant,expected);
            while(true)
            {
                var (request,bytes)=await pipe.ReceiveAsync(false,token,viewport:true);
                switch(request.Op)
                {
                    case "companion" when request.Role!=null &&
                        expected.Any(d=>d.Key==request.Key && (d.OwnerKey??primary.Key)==request.Owner &&
                            (request.Role=="image"?d.Role is not ("material" or "buffer"):d.Role==request.Role)):
                        await companions.AnswerAsync(pipe,request,token);
                        break;
                    case "companion": throw new ReadFailure("unsupported_scene");
                    case "viewport":
                        var actual=await companions.FinishAsync(token);
                        var prior=expected.Select(d=>(d.Key,d.Bytes,d.Sha256)).ToHashSet();
                        if (actual.Any(d=>!d.Available || !prior.Contains((d.Key,d.Bytes,d.Sha256))))
                            throw new ReadFailure("stale_snapshot");
                        if (actual.Select(d=>d.Key).Distinct().Count()!=expected.Select(d=>d.Key).Distinct().Count())
                            throw new ReadFailure("unsupported_scene");
                        if(imported)
                        {
                            if(request.Mesh is not {Reader:"clay.4",Instances:>0 and <=8192,Bounds.Length:3} evidence ||
                                evidence.Materials.Length is <1 or >128 || evidence.Materials.Any(n=>n==null || n.Length>512 || n.Any(char.IsControl)) ||
                                evidence.FlatColors.Length>evidence.Materials.Length ||
                                evidence.FlatColors.Any(i=>i<0 || i>=evidence.Materials.Length) ||
                                evidence.FlatColors.Distinct().Count()!=evidence.FlatColors.Length ||
                                evidence.Bounds.Any(v=>!float.IsFinite(v) || v<0) || evidence.Bounds.Max()<=0)
                                throw new ReadFailure("invalid_format_response");
                            if(evidence.Materials.Length!=slots)throw new ReadFailure("unsupported_scene");
                        }
                        else Require(request.Mesh==null);
                        return Decode(bytes,triangles,slots,token) with {Evidence=request.Mesh};
                    case "failure": throw new ReadFailure(FormatResults.Code(request.Code));
                    default: throw new ReadFailure("invalid_format_response");
                }
            }
        },ct);
    }

    static void Require(bool valid)
    {
        if(!valid)throw new ReadFailure("invalid_format_response");
    }

    internal static MaterialView Decode(byte[] data,int triangles,int slots,CancellationToken ct)
    {
        using var stream=new MemoryStream(data,false);
        using var r=new BinaryReader(stream);
        Require(data.Length is >=16 and <=FileLimit && r.ReadBytes(4).AsSpan().SequenceEqual("PBR2"u8));
        int actualSlots=r.ReadInt32(),count=r.ReadInt32(),facesReported=r.ReadInt32();
        Require(actualSlots is >0 and <=128 && count is >0 and <=1024 && facesReported is >0 and <=500000);
        if(actualSlots!=slots || facesReported!=triangles)throw new ReadFailure("unsupported_scene");
        List<MeshBuffer> parts=[];
        int vertices=0,indices=0;
        for(int i=0;i<count;i++)
        {
            ct.ThrowIfCancellationRequested();
            int slot=r.ReadInt32(),n=r.ReadInt32(),size=r.ReadInt32();
            Require(slot>=0 && slot<slots && n is >0 and <=600000 && (vertices+=n)<=600000 &&
                size is >0 and <=1500000 && size%3==0 && (indices+=size)<=triangles*3 &&
                stream.Length-stream.Position>=n*48L+size*4L);
            var buffer=new float[MeshBuffer.Stride*n];
            for(int j=0;j<buffer.Length;j++)
            {
                float value=r.ReadSingle();
                float limit=(j%MeshBuffer.Stride) switch {<3=>.501f,6 or 7=>1e8f,_=>1.001f};
                Require(float.IsFinite(value) && MathF.Abs(value)<=limit);
                buffer[j]=value;
            }
            for (int k=0;k<buffer.Length;k+=MeshBuffer.Stride)
            {
                float Norm(int start)=>buffer[start]*buffer[start]+buffer[start+1]*buffer[start+1]+buffer[start+2]*buffer[start+2];
                Require(Norm(k+3) is >.99f and <1.01f && Norm(k+8) is >.99f and <1.01f &&
                    MathF.Abs(buffer[k+11])==1 &&
                    MathF.Abs(buffer[k+8]*buffer[k+3]+buffer[k+9]*buffer[k+4]+buffer[k+10]*buffer[k+5])<.01f);
            }
            var faces=new int[size];
            for(int k=0;k<size;k++)
            {
                int index=r.ReadInt32();
                Require(index>=0 && index<n);
                faces[k]=index;
            }
            parts.Add(new(slot,buffer,faces));
        }
        Require(indices==triangles*3);
        DisplayMap? Map()
        {
            int w=r.ReadInt32(),h=r.ReadInt32();
            if(w==0 && h==0)return null;
            Require(w is >0 and <=512 && h is >0 and <=512 && stream.Length-stream.Position>=w*h*4);
            return new(w,h,r.ReadBytes(w*h*4));
        }
        List<SurfaceMaps> maps=[];
        for(int i=0;i<slots;i++)
        {
            ct.ThrowIfCancellationRequested();
            int both=r.ReadInt32();
            Require(both is 0 or 1);
            maps.Add(new(both==1,Map(),Map(),Map(),Map()));
        }
        Require(stream.Position==stream.Length);
        return new(parts.AsReadOnly(),maps.AsReadOnly());
    }

    // Reuse the original bounded still/inspection path for covers and non-material
    // passes. Translate once, using only already validated buffers. The interactive
    // material mode uploads indexed buffers directly and never traverses this path.
    public static byte[] InspectionMesh(MaterialView scene,CancellationToken ct)
    {
        var solid=scene.Evidence?.FlatColors.ToHashSet()??[];
        var images=scene.Materials.Where((m,i)=>m.Color!=null && !solid.Contains(i)).Select(m=>m.Color!).ToArray();
        int faces=scene.Parts.Sum(p=>p.Indices.Length/3);
        long size=16L+64L*faces+8L*scene.Materials.Count+images.Sum(t=>8L+t.Width*t.Height*3L);
        if(size>FileLimit)throw new ReadFailure("budget");
        using var buffer=new MemoryStream((int)size);
        using var writer=new BinaryWriter(buffer);
        writer.Write("STV1"u8);
        writer.Write(faces);writer.Write(scene.Materials.Count);writer.Write(images.Length);
        foreach (var part in scene.Parts)
        {
            var indices=part.Indices.Span;
            var v=part.Vertices.Span;
            for(int i=0;i<indices.Length;i++)
            {
                if(i%3072==0)ct.ThrowIfCancellationRequested();
                if(i%3==0)writer.Write(part.Slot+1);
                int start=indices[i]*MeshBuffer.Stride;
                writer.Write(v[start]);writer.Write(-v[start+2]);writer.Write(v[start+1]);
                writer.Write(v[start+6]);writer.Write(v[start+7]);
            }
        }
        int image=0;
        for(int i=0;i<scene.Materials.Count;i++)
        {
            var material=scene.Materials[i];
            if (solid.Contains(i) && material.Color!=null)
            {
                Require(material.Color is {Width:1,Height:1,Rgba.Length:4});
                writer.Write(material.Color.Rgba.Span);
            }
            else writer.Write(0xffffffffu);
            writer.Write(material.Color==null || solid.Contains(i)?0:++image);
        }
        foreach (var texture in images)
        {
            writer.Write(texture.Width);writer.Write(texture.Height);
            var rgba=texture.Rgba.Span;
            for(int i=0;i<rgba.Length;i+=4) writer.Write(rgba.Slice(i,3));
        }
        return buffer.ToArray();
    }
}
