using System.Numerics;
using SharpGLTF.Schema2;
using StbImageSharp;

namespace SceneTrove.SceneWorker;

// The pipe carries indexed, normalized display data. Never reinterpret display
// coordinates or filtered texture pixels as real measurements or source files.
internal static partial class SceneData
{
    sealed record Part(int Slot,Vector3[] Points,Vector3[] Normals,Vector2[] UV,Vector4[] Tangents,int[] Indices);
    static void Require(bool ok)
    {
        if(!ok) throw new InvalidDataException();
    }

    public static byte[] Build(ModelRoot model)=>Build(model,out _,false);

    public static byte[] Build(ModelRoot model,out MeshEvidence evidence,bool inspection=true)
    {
        if(model.DefaultScene==null || model.LogicalSkins.Count>0 || model.LogicalAnimations.Count>0 ||
            model.LogicalMaterials.Count>128 || model.LogicalNodes.Count>8192)
            throw new NotSupportedException();
        var parts=new List<Part>();
        Vector3 min=new(float.MaxValue),max=new(float.MinValue);
        int vertices=0,faces=0,instances=0;
        foreach(var node in Node.Flatten(model.DefaultScene).Where(n=>n.Mesh!=null))
        {
            instances++;
            var transform=node.WorldMatrix;
            Require(Matrix4x4.Invert(transform,out var inv));
            var normals=Matrix4x4.Transpose(inv);
            bool mirror=transform.GetDeterminant()<0;
            var decoder=SharpGLTF.Runtime.MeshDecoder.Decode(node.Mesh);
            foreach(var primitive in node.Mesh.Primitives)
            {
                if(primitive.MorphTargetsCount!=0 || parts.Count>=1024)
                    throw new NotSupportedException();
                var positions=primitive.GetVertexAccessor("POSITION").AsVector3Array();
                var normal=primitive.GetVertexAccessor("NORMAL")?.AsVector3Array();
                var uv=primitive.GetVertexAccessor("TEXCOORD_0")?.AsVector2Array();
                if(normal!=null && normal.Count!=positions.Count || uv!=null && uv.Count!=positions.Count)
                    throw new NotSupportedException();
                vertices=checked(vertices+positions.Count);
                if(vertices>600000) throw new OverflowException();
                var points=new Vector3[positions.Count];
                var unit=new Vector3[positions.Count];
                var tangent=new Vector4[positions.Count];
                var verticesForLighting=decoder.Primitives[primitive.LogicalIndex];
                for(int i=0;i<positions.Count;i++)
                {
                    var v=Vector3.Transform(positions[i],transform);
                    var n=Vector3.TransformNormal(normal?[i]??verticesForLighting.GetNormal(i),normals);
                    Require(float.IsFinite(v.LengthSquared()) && float.IsFinite(n.LengthSquared()) &&
                        n.LengthSquared()>1e-12f && float.IsFinite(uv?[i].LengthSquared()??0));
                    points[i]=v;unit[i]=Vector3.Normalize(n);
                    // SharpGLTF derives a display tangent frame if one was not authored.
                    var t=verticesForLighting.GetTangent(i);
                    var dir=Vector3.TransformNormal(new Vector3(t.X,t.Y,t.Z),transform);
                    dir-=Vector3.Dot(dir,unit[i])*unit[i];
                    if(!float.IsFinite(dir.LengthSquared()) || dir.LengthSquared()<=1e-12f ||
                        !float.IsFinite(t.W) || MathF.Abs(t.W)<=.99f)
                    {
                        if(primitive.Material?.FindChannel("Normal")?.Texture!=null)throw new NotSupportedException();
                        dir=Vector3.Cross(unit[i],MathF.Abs(unit[i].Y)<.9f?Vector3.UnitY:Vector3.UnitX);
                        t.W=1;
                    }
                    tangent[i]=new(Vector3.Normalize(dir),MathF.Sign(t.W)*(mirror?-1:1));
                    min=Vector3.Min(min,v);max=Vector3.Max(max,v);
                }
                var indices=new List<int>();
                foreach(var (a,b,c) in primitive.GetTriangleIndices())
                {
                    if(++faces>500000) throw new OverflowException();
                    Require((uint)a<points.Length && (uint)b<points.Length && (uint)c<points.Length);
                    indices.Add(a);indices.Add(mirror?c:b);indices.Add(mirror?b:c);
                }
                if(indices.Count!=0) parts.Add(new(primitive.Material?.LogicalIndex??0,points,unit,uv?.ToArray()??new Vector2[positions.Count],tangent,indices.ToArray()));
            }
        }
        var bounds=max-min;
        evidence=new("sharp-gltf",false,instances,[],[],[bounds.X,bounds.Z,bounds.Y]);
        using var result=Geometry(parts,Math.Max(1,model.LogicalMaterials.Count),faces,min,max);
        using var writer=new BinaryWriter(result);
        if(model.LogicalMaterials.Count==0)writer.Write(new byte[36]);
        long pixels=0;
        foreach(var material in model.LogicalMaterials)
        {
            if(!inspection && (material.Alpha!=AlphaMode.OPAQUE || material.Unlit)) throw new NotSupportedException();
            var color=material.FindChannel("BaseColor");
            var factors=color?.Color??Vector4.One;
            var mr=material.FindChannel("MetallicRoughness");
            float rough=mr?.GetFactor("RoughnessFactor")??1;
            float metal=mr?.GetFactor("MetallicFactor")??1;
            writer.Write(material.DoubleSided?1:0);
            Image(writer,color,ref pixels,factors,true);
            Image(writer,material.FindChannel("Normal"),ref pixels,Vector4.One,false);
            Image(writer,mr,ref pixels,new(1,rough,metal,1),false);
            Image(writer,material.FindChannel("Occlusion"),ref pixels,Vector4.One,false);
        }
        if(result.Length>48<<20) throw new OverflowException();
        return result.ToArray();
    }

    static MemoryStream Geometry(List<Part> parts,int slots,int faces,Vector3 min,Vector3 max)
    {
        var extent=max-min;
        float scale=MathF.Max(extent.X,MathF.Max(extent.Y,extent.Z));
        Require(faces>0 && scale>1e-9f && float.IsFinite(scale));
        var center=min+extent/2;
        long bytes=16+parts.Sum(p=>12L+p.Points.Length*48L+p.Indices.Length*4L);
        if(bytes>48<<20) throw new OverflowException();
        var result=new MemoryStream((int)bytes);
        using var writer=new BinaryWriter(result,System.Text.Encoding.UTF8,true);
        writer.Write("PBR2"u8);
        writer.Write(slots);writer.Write(parts.Count);writer.Write(faces);
        foreach(var part in parts)
        {
            writer.Write(part.Slot);writer.Write(part.Points.Length);writer.Write(part.Indices.Length);
            for(int i=0;i<part.Points.Length;i++)
            {
                var pos=(part.Points[i]-center)/scale;
                var n=part.Normals[i];var uv=part.UV[i];
                writer.Write(pos.X);writer.Write(pos.Y);writer.Write(pos.Z);
                writer.Write(n.X);writer.Write(n.Y);writer.Write(n.Z);
                writer.Write(uv.X);writer.Write(uv.Y);
                var tangent=part.Tangents[i];
                writer.Write(tangent.X);writer.Write(tangent.Y);writer.Write(tangent.Z);writer.Write(tangent.W);
            }
            foreach(var index in part.Indices) writer.Write(index);
        }
        return result;
    }

    static void Image(BinaryWriter target,MaterialChannel? channel,ref long pixels,Vector4 factor,bool srgb)
    {
        var texture=channel?.Texture;
        byte[]? content=null;
        if(texture!=null)
        {
            if(channel!.Value.TextureCoordinate!=0 || channel.Value.TextureTransform!=null)
                throw new NotSupportedException();
            var image=texture.PrimaryImage.Content;
            if(!image.IsPng && !image.IsJpg) throw new NotSupportedException();
            content=image.Content.ToArray();
        }
        Map(target,content,ref pixels,factor,srgb);
    }

    static void Map(BinaryWriter target,byte[]? bytes,ref long pixels,Vector4 factor,bool srgb)
    {
        if (bytes==null && factor==Vector4.One)
        {
            target.Write(0);target.Write(0);return;
        }
        int w=1,h=1;
        byte[] input=[255,255,255,255];
        if(bytes!=null)
        {
            if (!bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10]) &&
                !bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[255,216,255])) throw new NotSupportedException();
            using var stream=new MemoryStream(bytes,false);
            var info=ImageInfo.FromStream(stream)??throw new InvalidDataException();
            if(info.Width is <=0 or >16384 || info.Height is <=0 or >16384 ||
                (long)info.Width*info.Height>16_777_216 || (pixels+=(long)info.Width*info.Height)>33_554_432)
                throw new OverflowException();
            stream.Position=0;
            var frame=ImageResult.FromStream(stream,ColorComponents.RedGreenBlueAlpha);
            w=frame.Width;h=frame.Height;input=frame.Data;
            Require(w==info.Width && h==info.Height && input.Length==checked(w*h*4));
        }
        int step=(Math.Max(w,h)+511)/512;
        int outW=(w+step-1)/step,outH=(h+step-1)/step;
        if(target.BaseStream.Length+8L+outW*outH*4>48<<20)throw new OverflowException();
        target.Write(outW);target.Write(outH);
        static byte Scale(byte v,float k,bool gamma)
        {
            if(!float.IsFinite(k) || k<0 || k>1) throw new InvalidDataException();
            if(k==1) return v;
            float x=v/255f;
            if(gamma) x=x<=0.04045f?x/12.92f:MathF.Pow((x+.055f)/1.055f,2.4f);
            x*=k;
            if(gamma) x=x<=0.0031308f?12.92f*x:1.055f*MathF.Pow(x,1f/2.4f)-.055f;
            return (byte)Math.Clamp((int)MathF.Round(255*x),0,255);
        }
        for(int y=0;y<h;y+=step)
        for(int x=0;x<w;x+=step)
        {
            int offset=(y*w+x)*4;
            target.Write(Scale(input[offset],factor.X,srgb));
            target.Write(Scale(input[offset+1],factor.Y,srgb));
            target.Write(Scale(input[offset+2],factor.Z,srgb));
            target.Write((byte)255);
        }
    }
}
