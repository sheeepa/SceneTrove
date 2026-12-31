using System.Numerics;
using Prowl.Clay;
using Prowl.Clay.Importer;
using Prowl.Vector;

namespace SceneTrove.SceneWorker;

internal sealed record MeshEvidence(string Reader,bool GeneratedNormals,int Instances,int[] FlatColors,
    string[] Materials,float[] Bounds);

internal static partial class SceneData
{
    static Matrix4x4 World(Float4x4 m)=>new(
        m.c0.X,m.c0.Y,m.c0.Z,m.c0.W,m.c1.X,m.c1.Y,m.c1.Z,m.c1.W,
        m.c2.X,m.c2.Y,m.c2.Z,m.c2.W,m.c3.X,m.c3.Y,m.c3.Z,m.c3.W);

    static Vector3 V(Float3 v)=>new(v.X,v.Y,v.Z);

    public static (byte[] Bytes,MeshEvidence Facts) Import(SceneInput input,bool inspection=false)
    {
        var options=ModelImporterSettings.GameFast with
        {
            PostProcess=PostProcessFlags.Triangulate | PostProcessFlags.GenerateSmoothNormals |
                PostProcessFlags.JoinIdenticalVertices | PostProcessFlags.CalcTangentSpace | PostProcessFlags.ValidateDataStructure,
            MaxVerticesPerMesh=600000
        };
        var model=ModelImporter.Load(input.Name,options,input);
        if (input.Refused || model.Skins.Count>0 || model.AnimationClips.Count>0 ||
            model.Nodes.Count>8192 || model.Meshes.Count is <1 or >1024 || model.Materials.Count>129)
            throw new NotSupportedException();

        // The importer adds a fallback slot even when every face has an assigned material.
        var selected=model.Meshes.SelectMany(mesh=>mesh.SubMeshes).Where(s=>s.IndexCount>0)
            .Select(s=>s.MaterialIndex).Distinct().Order().ToArray();
        if (selected.Length is <1 or >128 || selected.Any(i=>i< -1 || i>=model.Materials.Count))
            throw new NotSupportedException();
        // Clay uses -1 when no material was authored. Supply just a neutral display
        // surface; the catalogue must not claim that an extra material was present.
        input.Unassigned=selected is [-1];
        var slots=selected.Select(i=>i<0?new Material { Name="",Metallic=0 }:model.Materials[i]).ToArray();
        var parts=new List<Part>();
        Vector3 min=new(float.MaxValue),max=new(float.MinValue);
        int vertices=0,faces=0,instances=0;
        foreach(var node in model.Nodes.Where(n=>n.MeshIndex>=0))
        {
            instances++;
            input.Nodes.Add(node.Name??"");
            var source=model.Meshes[node.MeshIndex];
            var world=World(node.WorldMatrix);
            Require(Matrix4x4.Invert(world,out var inverse));
            var normalMatrix=Matrix4x4.Transpose(inverse);
            bool mirror=world.GetDeterminant()<0;
            foreach(var sub in source.SubMeshes)
            {
                if(sub.IndexCount==0) continue;
                if(sub.Topology!=PrimitiveTopology.Triangles || sub.IndexCount%3!=0 ||
                    source.Normals==null || source.Normals.Length!=source.VertexCount) throw new NotSupportedException();
                int slot=Array.IndexOf(selected,sub.MaterialIndex);
                int count=source.VertexCount;
                faces=checked(faces+sub.IndexCount/3);
                vertices=checked(vertices+count);
                if (parts.Count>=1024 || faces>500000 || count<=0 || vertices>600000) throw new OverflowException();
                var uv=source.UVs?[0];
                var material=slots[slot];
                if (uv==null && (material.BaseColorTexture!=null || material.NormalTexture!=null ||
                    material.MetallicRoughnessTexture!=null || material.OcclusionTexture!=null))
                    throw new NotSupportedException();
                var points=new Vector3[count];
                var normals=new Vector3[count];
                var coords=new Vector2[count];
                var tangents=new Vector4[count];
                for(int i=0;i<count;i++)
                {
                    var p=V(Float4x4.TransformPoint(source.Vertices[i],node.WorldMatrix));
                    var n=Vector3.TransformNormal(V(source.Normals[i]),normalMatrix);
                    Require(float.IsFinite(p.LengthSquared()) && float.IsFinite(n.LengthSquared()) && n.LengthSquared()>1e-12f);
                    points[i]=p; normals[i]=n=Vector3.Normalize(n);
                    if(uv!=null)
                    {
                        // Clay's FBX import already converts V to the top-left image convention.
                        // Wavefront stores bottom-left coordinates. Flip its tangent frame as well.
                        coords[i]=new(uv[i].X,input.Fbx?uv[i].Y:1f-uv[i].Y);
                        Require(float.IsFinite(coords[i].LengthSquared()));
                    }
                    Vector3 t;
                    float hand=1;
                    if (source.Tangents is {} raw && raw.Length==count)
                    {
                        var v=raw[i];
                        t=Vector3.TransformNormal(new Vector3(v.X,v.Y,v.Z),world);
                        t-=Vector3.Dot(n,t)*n;
                        // Clay's generated frame and the runtime glTF frame use opposite bitangent signs.
                        // The V conversion on OBJ compensates for that change.
                        hand=input.Fbx?-v.W:v.W;
                    }
                    else t=Vector3.Zero;
                    if(!float.IsFinite(t.LengthSquared()) || !float.IsFinite(hand)) throw new InvalidDataException();
                    if(t.LengthSquared()<1e-12f || Math.Abs(hand)<.99f)
                    {
                        if(material.NormalTexture!=null) throw new NotSupportedException();
                        t=Vector3.Cross(n,Math.Abs(n.Y)<.9f?Vector3.UnitY:Vector3.UnitX);
                        hand=1;
                    }
                    tangents[i]=new(Vector3.Normalize(t),MathF.Sign(hand)*(mirror?-1:1));
                }
                int[] indices=new int[sub.IndexCount];
                for(int i=0;i<indices.Length;i+=3)
                    for(int j=0;j<3;j++)
                    {
                        int target=checked((int)source.Indices[sub.IndexStart+i+j]+sub.BaseVertex);
                        Require((uint)target<count);
                        indices[i+(mirror && j>0?3-j:j)]=target;
                        min=Vector3.Min(min,points[target]);max=Vector3.Max(max,points[target]);
                    }
                parts.Add(new(slot,points,normals,coords,tangents,indices));
            }
        }
        using var bytes=Geometry(parts,slots.Length,faces,min,max);
        using var writer=new BinaryWriter(bytes);
        long pixels=0;
        byte[]? Content(MaterialTextureSlot? binding,string slot,string role)
        {
            if (binding is not {} link) return null;
            if(link.UVChannel!=0 || link.Rotation!=0 || link.Offset.X!=0 || link.Offset.Y!=0 ||
                link.Scale.X!=1 || link.Scale.Y!=1) throw new NotSupportedException();
            var texture=model.Textures[link.TextureIndex];
            if (texture.EncodedBytes is {Length:>0} inline) return inline;
            if (string.IsNullOrWhiteSpace(texture.SourcePath)) throw new NotSupportedException();
            return input.Texture(texture.SourcePath,slot,role);
        }
        var solid=new List<int>();
        for(int i=0;i<slots.Length;i++)
        {
            var mat=slots[i];
            if (!inspection && (mat.AlphaMode!=MaterialAlphaMode.Opaque || mat.Unlit)) throw new NotSupportedException();
            writer.Write(mat.DoubleSided?1:0);
            var tint=mat.BaseColor;
            if(mat.BaseColorTexture==null) solid.Add(i);
            Map(writer,Content(mat.BaseColorTexture,mat.Name??"","baseColor"),ref pixels,new(tint.R,tint.G,tint.B,1),true);
            Map(writer,Content(mat.NormalTexture,mat.Name??"","normal"),ref pixels,Vector4.One,false);
            Map(writer,Content(mat.MetallicRoughnessTexture,mat.Name??"","metalRough"),ref pixels,new(1,mat.Roughness,input.Metal(mat.Name??"",mat.Metallic),1),false);
            Map(writer,Content(mat.OcclusionTexture,mat.Name??"","occlusion"),ref pixels,Vector4.One,false);
            if(bytes.Length>48<<20) throw new OverflowException();
        }
        string[] names=slots.Select(m=>m.Name??"").ToArray();
        if(names.Any(n=>n.Length>512 || n.Any(char.IsControl))) throw new InvalidDataException();
        var generated=model.Log.Entries.Any(e=>e.Message.Contains("generated normals",StringComparison.OrdinalIgnoreCase));
        var extent=max-min;
        return (bytes.ToArray(),new("clay.4",generated,instances,solid.ToArray(),names,[extent.X,extent.Z,extent.Y]));
    }
}
