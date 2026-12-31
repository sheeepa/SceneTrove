using System.Buffers.Binary;
using System.Numerics;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Formats;

public sealed class StaticMesh
{
    internal readonly record struct Corner(Vector3 Point,Vector2 Uv);
    internal readonly record struct Face(Corner A,Corner B,Corner C,int Slot,Vector3 Normal);
    internal readonly record struct Swatch(Vector3 Base,int Texture);
    internal sealed record Texture(int Width,int Height,byte[] Rgb);

    // Display-only normals. Do not blend across material seams or pronounced folds.
    readonly Dictionary<(Vector3,int),Vector3> smoothing=[];
    internal Vector3 Smooth(Vector3 point,int slot,Vector3 flat)
    {
        if(!smoothing.TryGetValue((point,slot),out var sum) || sum.LengthSquared()<1e-12f) return flat;
        var average=Vector3.Normalize(sum);
        return Vector3.Dot(average,flat)>0.86f?average:flat;
    }

    internal Face[] Faces { get; }
    internal Swatch[] Materials { get; }
    internal Texture[] Images { get; }
    public int Triangles=>Faces.Length;
    public int Slots=>Materials.Length;
    public int Maps=>Images.Length;
    public int Positions {get;}
    public bool HasUv {get;}
    internal Vector3 Min {get;}
    internal Vector3 Max {get;}

    static void Require(bool ok)
    {
        if(!ok) throw new ReadFailure("invalid_format_response");
    }

    public StaticMesh(byte[] data,CancellationToken ct)
    {
        Require(data.Length is >=16 and <=(48<<20) && data.AsSpan(0,4).SequenceEqual("STV1"u8));
        int pos=4;
        int Int()
        {
            Require(data.Length-pos>=4);
            int value=BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos));
            pos+=4;
            return value;
        }
        float Scalar(float bound)
        {
            float value=BitConverter.Int32BitsToSingle(Int());
            Require(float.IsFinite(value) && MathF.Abs(value)<=bound);
            return value;
        }
        Corner Read()=>new(new(Scalar(0.501f),Scalar(0.501f),Scalar(0.501f)),new(Scalar(1e8f),Scalar(1e8f)));
        int count=Int(),slots=Int(),images=Int();
        Require(count is >0 and <=500000 && slots is >=0 and <=2048 && images is >=0 and <=128 &&
            data.Length>=16+64*count+8*(slots+images));
        Faces=new Face[count];
        Materials=new Swatch[slots];
        Images=new Texture[images];
        var positions=new HashSet<Vector3>();
        Vector3 lo=new(1),hi=new(-1);
        void Track(Corner vertex)
        {
            lo=Vector3.Min(lo,vertex.Point);
            hi=Vector3.Max(hi,vertex.Point);
            positions.Add(vertex.Point);
        }
        void Accumulate(Vector3 point,int slot,Vector3 normal)
        {
            var id=(point,slot);
            smoothing[id]=smoothing.GetValueOrDefault(id)+normal;
        }
        int visible=0;
        for(int i=0;i<count;i++)
        {
            if((i&1023)==0) ct.ThrowIfCancellationRequested();
            int index=Int();
            Require(index>=0 && index<=slots);
            var a=Read();var b=Read();var c=Read();
            Track(a); Track(b); Track(c);
            var normal=Vector3.Cross(b.Point-a.Point,c.Point-a.Point);
            if(normal.LengthSquared()>1e-22f) {normal=Vector3.Normalize(normal);visible++;}
            else normal=Vector3.Zero;
            var u=b.Uv-a.Uv;
            var v=c.Uv-a.Uv;
            if(MathF.Abs(u.X*v.Y-u.Y*v.X)>1e-12f) HasUv=true;
            Faces[i]=new(a,b,c,index-1,normal);
            if(count<=120000)
            {
                Accumulate(a.Point,index-1,normal);
                Accumulate(b.Point,index-1,normal);
                Accumulate(c.Point,index-1,normal);
            }
        }
        Require(visible>0);
        Positions=positions.Count;
        Min=lo;
        Max=hi;
        for(int i=0;i<slots;i++)
        {
            var color=new Vector3(data[pos],data[pos+1],data[pos+2]);
            Require(data[pos+3]==255);
            pos+=4;
            int surface=Int();
            Require(surface>=0 && surface<=images);
            Materials[i]=new(color,surface-1);
        }
        for(int i=0;i<images;i++)
        {
            int w=Int(),h=Int();
            Require(w is >0 and <=512 && h is >0 and <=512 && data.Length-pos>=w*h*3);
            Images[i]=new(w,h,data.AsSpan(pos,w*h*3).ToArray());
            pos+=w*h*3;
        }
        Require(pos==data.Length);
    }
}
