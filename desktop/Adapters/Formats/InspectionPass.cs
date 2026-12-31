using System.Numerics;
using SceneTrove.Kernel;
using System.Runtime.InteropServices;
using Silk.NET.OpenGLES;

[assembly:DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory|DllImportSearchPath.System32)]

namespace SceneTrove.Adapters.Formats;

// The same orthographic projection is used for inspection and saved library artwork.
public static class InspectionPass
{
    public enum Pass { Material, Clay, Wireframe, FaceNormals, Uv }
    public enum Rig { Studio, Daylight, Evening }
    public readonly record struct Camera(float Orbit,float Tilt,float Scale,float PanX,float PanY,Pass Mode,Rig Light,int Slot);
    public sealed record Image(int[] Bgra,int Visible);

    static int Pack(Vector3 rgb) => unchecked((int)0xff000000) |
        Math.Clamp((int)(rgb.X+0.5f),0,255)<<16 | Math.Clamp((int)(rgb.Y+0.5f),0,255)<<8 |
        Math.Clamp((int)(rgb.Z+0.5f),0,255);

    static (Vector3 Key,Vector3 Sun,Vector3 Fill,Vector3 Top,Vector3 Floor) Light(Rig rig) => rig switch
    {
        Rig.Daylight=>(Vector3.Normalize(new(0.65f,0.45f,0.85f)),new(0.74f,0.75f,0.78f),new(0.42f,0.46f,0.51f),
            new(102,120,135),new(52,60,66)),
        Rig.Evening=>(Vector3.Normalize(new(0.86f,0.28f,0.22f)),new(1.04f,0.63f,0.36f),new(0.35f,0.38f,0.5f),
            new(78,54,56),new(31,27,35)),
        _=>(Vector3.Normalize(new(-0.6f,0.5f,0.82f)),new(0.78f,0.75f,0.72f),new(0.43f,0.44f,0.48f),
            new(63,65,72),new(31,31,34))
    };

    static float Edge(Vector3 a,Vector3 b,float x,float y) => (b.X-a.X)*(y-a.Y)-(b.Y-a.Y)*(x-a.X);

    public static Image Render(StaticMesh mesh,Camera camera,int width,int height,CancellationToken ct)
    {
        if(width is <64 or >1600 || height is <64 or >1600 || (long)width*height>1800000 ||
            !(MathF.Abs(camera.Orbit)<=3600 && MathF.Abs(camera.Tilt)<=89.95f &&
            camera.Scale is >=0.15f and <=8f && MathF.Abs(camera.PanX)<=2f && MathF.Abs(camera.PanY)<=2f) ||
            !Enum.IsDefined(camera.Mode) || !Enum.IsDefined(camera.Light) ||
            camera.Slot< -1 || camera.Slot>=mesh.Slots) throw new ReadFailure("invalid_input");
        float yaw=camera.Orbit*(MathF.PI/180), pitch=camera.Tilt*(MathF.PI/180);
        Vector3 eye=new(MathF.Sin(yaw)*MathF.Cos(pitch),-MathF.Cos(yaw)*MathF.Cos(pitch),MathF.Sin(pitch));
        Vector3 right=new(MathF.Cos(yaw),MathF.Sin(yaw),0);
        Vector3 up=Vector3.Cross(eye,right);
        int length=width*height;
        int[] color=new int[length];
        using var target=new Surface(width,height,ct);
        var (key,sun,fill,top,floor)=Light(camera.Light);
        float side=Math.Min(width,height);
        float cx=width*0.5f+side*camera.PanX,cy=height*0.5f+side*camera.PanY;
        float scale=side*0.81f*camera.Scale/MathF.Max(1,(mesh.Max-mesh.Min).Length()*0.83f);
        Vector3 Project(Vector3 p) => new(cx+Vector3.Dot(p,right)*scale,cy-Vector3.Dot(p,up)*scale,Vector3.Dot(p,eye));
        for(int y=0;y<height;y++)
        {
            if((y&63)==0) ct.ThrowIfCancellationRequested();
            float t=(float)y/height;
            int value=Pack(Vector3.Lerp(top,floor,t*t*(3-2*t)));
            Array.Fill(color,value,y*width,width);
        }
        var eyeLight=Vector3.Normalize(right*key.X+eye*key.Y+up*key.Z);
        var half=Vector3.Normalize(eye+eyeLight);
        int faceId=0;
        long budget=160_000_000;
        foreach(ref readonly var face in mesh.Faces.AsSpan())
        {
            if((++faceId&255)==0) ct.ThrowIfCancellationRequested();
            if (camera.Slot>=0 && face.Slot!=camera.Slot || face.Normal==Vector3.Zero) continue;
            var a=Project(face.A.Point); var b=Project(face.B.Point); var c=Project(face.C.Point);
            float area=Edge(a,b,c.X,c.Y);
            if(MathF.Abs(area)<0.000001f) continue;
            var low=Vector3.Min(a,Vector3.Min(b,c));
            var high=Vector3.Max(a,Vector3.Max(b,c));
            int x0=Math.Max(0,(int)MathF.Floor(low.X)),x1=Math.Min(width-1,(int)high.X);
            int y0=Math.Max(0,(int)MathF.Floor(low.Y)),y1=Math.Min(height-1,(int)high.Y);
            if(x1<x0 || y1<y0) continue;
            if((budget-=(long)(x1-x0+1)*(y1-y0+1))<0) throw new ReadFailure("render_budget");
            var mat=face.Slot<0 ? new StaticMesh.Swatch(new(190,180,160),-1) : mesh.Materials[face.Slot];
            var texture=mat.Texture<0 ? null : mesh.Images[mat.Texture];
            var faceNormal=face.Normal;
            int slot=face.Slot;
            float sideSign=Vector3.Dot(eye,faceNormal)<0?-1:1;
            Vector3 Shade(Vector3 point)
            {
                if(camera.Mode==Pass.FaceNormals) return (faceNormal+Vector3.One)*127.5f;
                if(camera.Mode is Pass.Uv or Pass.Wireframe) return Vector3.Zero;
                Vector3 normal=sideSign*mesh.Smooth(point,slot,faceNormal);
                float specular=MathF.Pow(MathF.Max(0,Vector3.Dot(normal,half)),36)*19;
                var light=fill*(1.02f+normal.Z*0.23f)+sun*MathF.Max(0,Vector3.Dot(normal,eyeLight));
                if(camera.Mode==Pass.Clay) return new Vector3(212,210,203)*light+new Vector3(specular);
                float rim=1-MathF.Abs(Vector3.Dot(normal,eye));
                return mat.Base*light + new Vector3(13,14,16)*(rim*rim);
            }
            var ca=Shade(face.A.Point);var cb=Shade(face.B.Point);var cc=Shade(face.C.Point);
            target.Triangle(new(a,ca,face.A.Uv,new(1,0,0)),new(b,cb,face.B.Uv,new(0,1,0)),
                new(c,cc,face.C.Uv,new(0,0,1)),camera.Mode,camera.Mode==Pass.Material?texture:null);
        }
        ct.ThrowIfCancellationRequested();
        return target.Snapshot(color,ct);
    }

    // Same ANGLE / GLES stack as the Avalonia viewport. Only explicit stills and
    // inspection overlays enter this offscreen pass. PBR stays with Aura3D.
    readonly record struct Vertex(Vector3 Point,Vector3 Tint,Vector2 Uv,Vector3 Edge);
    sealed class Surface : IDisposable
    {
        const string Angle="av_libglesv2";
        const int End=0x3038;
        [DllImport(Angle)] static extern nint EGL_GetPlatformDisplayEXT(int platform,nint device,int[] attributes);
        [DllImport(Angle)] static extern int EGL_Initialize(nint d,nint major,nint minor);
        [DllImport(Angle)] static extern int EGL_ChooseConfig(nint d,int[] attributes,out nint config,int max,out int count);
        [DllImport(Angle)] static extern nint EGL_CreateContext(nint d,nint config,nint shared,int[] attributes);
        [DllImport(Angle)] static extern nint EGL_CreatePbufferSurface(nint d,nint config,int[] attributes);
        [DllImport(Angle)] static extern int EGL_MakeCurrent(nint d,nint draw,nint read,nint context);
        [DllImport(Angle)] static extern nint EGL_GetProcAddress(string symbol);
        [DllImport(Angle)] static extern int EGL_DestroyContext(nint d,nint context);
        [DllImport(Angle)] static extern int EGL_DestroySurface(nint d,nint surface);
        [DllImport(Angle)] static extern int EGL_Terminate(nint d);
        [DllImport(Angle)] static extern int EGL_ReleaseThread();
        [DllImport(Angle)] static extern nint EGL_GetCurrentContext();

        const string VertexSource="""
            #version 300 es
            layout(location=0) in vec3 pos;
            layout(location=1) in vec3 tint;
            layout(location=2) in vec2 tex;
            layout(location=3) in vec3 bary;
            uniform vec2 size;
            out vec3 color;
            out vec2 uv;
            out vec3 edge;
            void main(){
                gl_Position=vec4(pos.xy*2.0/size-1.0,-pos.z,1.0);
                color=tint/255.0; uv=tex; edge=bary;
            }
            """;
        const string Diagnostic="""
            #version 300 es
            precision highp float;
            in vec3 color;
            in vec2 uv;
            in vec3 edge;
            uniform int mode;
            uniform sampler2D imageMap;
            out vec4 result;
            void main(){
                vec3 rgb=color;
                if(mode==1) rgb*=texture(imageMap,uv).rgb;
                if(mode==2) {
                    vec3 width=sqrt(dFdx(edge)*dFdx(edge)+dFdy(edge)*dFdy(edge));
                    rgb=(any(lessThan(edge,0.8*width))?vec3(255,205,120):vec3(37,37,43))/255.0;
                }
                if(mode==3) {
                    vec2 cell=uv*12.0, f=fract(cell);
                    rgb=any(lessThan(f,vec2(0.036)))?vec3(36,42,51):
                        all(greaterThan(f,vec2(0.93)))?vec3(254,189,82):
                        mod(floor(cell.x)+floor(cell.y),2.0)==0.0?vec3(69,112,137):vec3(211,220,212);
                    rgb/=255.0;
                }
                result=vec4(rgb,1.0);
            }
            """;
        static readonly SemaphoreSlim budget=new(1,1);
        readonly nint display,context,surface;
        readonly GL gl;
        readonly Dictionary<StaticMesh.Texture,uint> maps=[];
        readonly Vertex[] batch=new Vertex[3072];
        readonly int width,height,operation;
        int used;
        StaticMesh.Texture? active;
        static void Check(bool condition)
        {
            if(!condition)throw new ReadFailure("no_preview");
        }

        public Surface(int w,int h,CancellationToken ct)
        {
            budget.Wait(ct);
            try
            {
                width=w;height=h;
                Check(EGL_GetCurrentContext()==0);
                // Dedicated software D3D11 (WARP) display. Never change a window's current context.
                display=EGL_GetPlatformDisplayEXT(0x3202,0,[0x3203,0x3208,0x3209,0x320b,End]);
                Check(display!=0 && EGL_Initialize(display,0,0)!=0);
                Check(EGL_ChooseConfig(display,[0x3033,1,0x3040,0x40,0x3024,8,0x3023,8,0x3022,8,0x3021,8,
                    0x3025,24,End],out var config,1,out int n)!=0 && n!=0);
                context=EGL_CreateContext(display,config,0,[0x3098,3,End]);
                surface=EGL_CreatePbufferSurface(display,config,[0x3057,w,0x3056,h,End]);
                Check(context!=0 && surface!=0 && EGL_MakeCurrent(display,surface,surface,context)!=0);
                gl=GL.GetApi(EGL_GetProcAddress);
                var program=gl.CreateProgram();
                void Attach(ShaderType type,string src)
                {
                    uint shader=gl.CreateShader(type);
                    gl.ShaderSource(shader,src);
                    gl.CompileShader(shader);
                    gl.GetShader(shader,ShaderParameterName.CompileStatus,out int ok);
                    Check(ok==1);
                    gl.AttachShader(program,shader);
                    gl.DeleteShader(shader);
                }
                Attach(ShaderType.VertexShader,VertexSource);
                Attach(ShaderType.FragmentShader,Diagnostic);
                gl.LinkProgram(program);
                gl.GetProgram(program,ProgramPropertyARB.LinkStatus,out int linked);
                Check(linked==1);
                gl.UseProgram(program);
                gl.Uniform2(gl.GetUniformLocation(program,"size"),(float)w,(float)h);
                operation=gl.GetUniformLocation(program,"mode");
                gl.BindBuffer(BufferTargetARB.ArrayBuffer,gl.GenBuffer());
                void Attribute(uint index,int components,int offset)
                {
                    gl.EnableVertexAttribArray(index);
                    gl.VertexAttribPointer(index,components,VertexAttribPointerType.Float,false,44,(nint)offset);
                }
                Attribute(0,3,0);Attribute(1,3,12);Attribute(2,2,24);Attribute(3,3,32);
                gl.PixelStore(PixelStoreParameter.UnpackAlignment,1);
                gl.Enable(EnableCap.DepthTest);
                gl.DepthFunc(DepthFunction.Lequal);
                gl.ClearColor(0,0,0,0);
                gl.Clear(ClearBufferMask.ColorBufferBit|ClearBufferMask.DepthBufferBit);
            }
            catch(Exception e)
            {
                Dispose();
                if(e is OperationCanceledException or OutOfMemoryException)throw;
                throw new ReadFailure("no_preview");
            }
        }

        public void Triangle(Vertex a,Vertex b,Vertex c,Pass pass,StaticMesh.Texture? texture)
        {
            if(used==batch.Length || texture!=active) Flush();
            if(used==0)
            {
                gl.Uniform1(operation,pass==Pass.Uv?3:pass==Pass.Wireframe?2:texture==null?0:1);
                active=texture;
                if(texture!=null)
                {
                    if(!maps.TryGetValue(texture,out uint id))
                    {
                        maps.Add(texture,id=gl.GenTexture());
                        gl.BindTexture(TextureTarget.Texture2D,id);
                        gl.TexParameter(TextureTarget.Texture2D,TextureParameterName.TextureMinFilter,(int)GLEnum.Linear);
                        gl.TexImage2D<byte>(TextureTarget.Texture2D,0,InternalFormat.Rgb,(uint)texture.Width,
                            (uint)texture.Height,0,PixelFormat.Rgb,PixelType.UnsignedByte,texture.Rgb.AsSpan());
                    }
                    else gl.BindTexture(TextureTarget.Texture2D,id);
                }
            }
            batch[used++]=a;batch[used++]=b;batch[used++]=c;
        }

        void Flush()
        {
            if(used==0)return;
            gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer,batch.AsSpan(0,used),BufferUsageARB.StreamDraw);
            gl.DrawArrays(PrimitiveType.Triangles,0,(uint)used);
            used=0;
        }

        public Image Snapshot(int[] color,CancellationToken ct)
        {
            Flush();
            var rgba=new int[color.Length];
            gl.ReadPixels<int>(0,0,(uint)width,(uint)height,PixelFormat.Rgba,PixelType.UnsignedByte,rgba.AsSpan());
            Check(gl.GetError()==GLEnum.NoError);
            int visible=0;
            for(int i=0;i<rgba.Length;i++)
            {
                if((i&65535)==0)ct.ThrowIfCancellationRequested();
                int p=rgba[i];
                if(p>=0)continue;
                color[i]=(p&unchecked((int)0xff00ff00))|((p&255)<<16)|((p>>16)&255);
                visible++;
            }
            return new(color,visible);
        }

        public void Dispose()
        {
            try
            {
                gl?.Dispose();
                if(display==0)return;
                EGL_MakeCurrent(display,0,0,0);
                if(surface!=0)EGL_DestroySurface(display,surface);
                if(context!=0)EGL_DestroyContext(display,context);
                EGL_Terminate(display);
                EGL_ReleaseThread();
            }
            finally {budget.Release();}
        }
    }
}
