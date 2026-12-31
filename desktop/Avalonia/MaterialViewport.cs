using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Aura3D.Avalonia;
using Aura3D.Core.Nodes;
using Aura3D.Core.Resources;
using Aura3D.Pipeline.PBRForward;
using Avalonia.OpenGL;
using Avalonia.Threading;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SkiaSharp;

namespace SceneTrove.Studio;

// A control owns one device binding. The library lends only normalized geometry and
// checked pixel buffers. Only a requested cover reads back this control's framebuffer.
internal sealed class MaterialViewport : Aura3DView
{
    readonly MaterialView data;
    readonly Action<MaterialViewport,Exception?> present;
    readonly List<(Mesh Mesh,int Slot)> meshes=[];
    readonly Dictionary<LightRig,CubeTexture> lights=[];
    CameraPose pose=new();
    LightRig? activeLight;
    bool retired,failed;
    long sequence;
    TaskCompletionSource<int[]>? capture;
    internal int Frames {get;private set;}
    internal int Saves {get;private set;}
    internal int Released {get;private set;}
    internal int DeviceRestores {get;private set;}

    public MaterialViewport(MaterialView data,Action<MaterialViewport,Exception?> present)
    {
        this.data=data;
        this.present=present;
        IsHitTestVisible=false;
        CreateRenderPipeline=PBRForwardPipeline.CreateInstance;
        AutoRequestNextFrameRendering=false;
        PipelineSettings.IblAmbientIntensity=1f;
        PipelineSettings.EnableFrustumCulling=false;
        PipelineSettings.EnableFxaa=true;
        ContextRestored+=(_,_)=>DeviceRestores++;
    }

    static Texture Map(DisplayMap? map,byte[] defaultPixel,bool color=false)
    {
        var texture=new Texture().SetColorFormat(ColorFormat.RGBA);
        if(map==null)texture.SetLdrData(defaultPixel,1,1);
        else texture.SetLdrData(map.Rgba.Span,(uint)map.Width,(uint)map.Height);
        return texture.SetIsGammaSpace(color);
    }

    // In Aura3D 0.0.5 the ambient pass binds the occlusion sampler but uses a constant.
    // Use the public material override only on this exact pair of upstream resources.
    // An unfamiliar revision must be reviewed with the R-only comparison before use.
    static string Resource(string name,string expected)
    {
        using var source=typeof(PBRForwardPipeline).Assembly.GetManifestResourceStream(
            "Aura3D.Pipeline.PBRForward.Resources."+name) ?? throw new ReadFailure("unverified_shader");
        if (source.Length is <=0 or >262144) throw new ReadFailure("unverified_shader");
        var bytes=new byte[source.Length];
        source.ReadExactly(bytes);
        if(Convert.ToHexStringLower(SHA256.HashData(bytes))!=expected) throw new ReadFailure("unverified_shader");
        return Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
    }

    static Material Prepare(SurfaceMaps maps,string pass,string vertex,string ambient)
    {
        var material=new Material {DoubleSided=maps.DoubleSided};
        material.BaseColor=Map(maps.Color,[255,255,255,255],true);
        material.Normal=Map(maps.Normal,[128,128,255,255]);
        material.SetTexture("MetallicRoughness",Map(maps.MetalRough,[255,255,255,255]));
        // Only an explicitly bound glTF occlusion channel contributes a texture.
        material.SetTexture("Occlusion",Map(maps.Occlusion,[255,255,255,255]));
        material.SetShaderSource(pass,ShaderType.Vertex,vertex);
        material.SetShaderSource(pass,ShaderType.Fragment,ambient);
        return material;
    }

    protected override void OnSceneInitialized()
    {
        base.OnSceneInitialized();
        if (retired) return;
        try
        {
            var scene=Scene??throw new ReadFailure("context_lost");
            var pass=scene.RenderPipeline.EveryCameraRenderPasses.Single(p=>p.ShaderName=="PBRForwardIBLAmbientPass");
            var vertex=Resource("MeshVertexShader","28334cfaf3434a79f5b79fb08d75ebf25ecf99b4b883ae766b921dcb49d2a6c7");
            var fragment=Resource("IblAmbientFragmentShader","c6b02481a1a8fc6a540ef7b91361f29d8c5f23cc1f7d42229b13efff5beba65b");
            const string before="float ao = 1.0;";
            if(fragment.Split(before).Length!=2) throw new ReadFailure("unverified_shader");
            string ambient=fragment.Replace(before,"float ao = texture(Texture_Occlusion, vTexCoord).r;");
            var surfaces=data.Materials.Select(s=>Prepare(s,pass.ShaderName,vertex,ambient)).ToArray();
            meshes.Clear();
            foreach(var part in data.Parts)
            {
                var v=part.Vertices.Span;
                var positions=new List<float>(v.Length/MeshBuffer.Stride*3);
                var normals=new List<float>(positions.Capacity);
                var uv=new List<float>(v.Length/MeshBuffer.Stride*2);
                var tangents=new List<float>(positions.Capacity);
                var bitangents=new List<float>(positions.Capacity);
                for (int i=0;i<v.Length;i+=MeshBuffer.Stride)
                {
                    positions.AddRange(v.Slice(i,3));
                    normals.AddRange(v.Slice(i+3,3));
                    uv.AddRange(v.Slice(i+6,2));
                    tangents.AddRange(v.Slice(i+8,3));
                    var b=Vector3.Cross(new Vector3(v.Slice(i+3,3)),new Vector3(v.Slice(i+8,3)))*v[i+11];
                    bitangents.Add(b.X);bitangents.Add(b.Y);bitangents.Add(b.Z);
                }
                var geometry=new Geometry();
                geometry.SetVertexAttribute(BuildInVertexAttribute.Position,3,positions);
                geometry.SetVertexAttribute(BuildInVertexAttribute.Normal,3,normals);
                geometry.SetVertexAttribute(BuildInVertexAttribute.TexCoord_0,2,uv);
                geometry.SetVertexAttribute(BuildInVertexAttribute.Tangent,3,tangents);
                geometry.SetVertexAttribute(BuildInVertexAttribute.Bitangent,3,bitangents);
                geometry.SetIndices(part.Indices.ToArray().Select(i=>checked((uint)i)).ToArray());
                var mesh=new Mesh {Geometry=geometry,Material=surfaces[part.Slot]};
                meshes.Add((mesh,part.Slot));
                scene.AddNode(mesh);
            }
            scene.ShowGrid=false;
            scene.ShowAxisGizmo=false;
            MainCamera.SetClippingPlanes(.05f,16f);
            MainCamera.IsRenderBackground=false;
            activeLight=null;
            ApplyPose();
        }
        catch(Exception error){Fail(error);}
    }

    static CubeTexture EnvironmentMap(LightRig light)
    {
        var texture=new CubeTexture {Width=16,Height=16,IsHdr=true};
        texture.SetColorFormat(ColorFormat.RGB).SetIsGammaSpace(false);
        for(int face=0;face<6;face++)
        {
            var pixels=new float[16*16*3];
            for(int i=0;i<256;i++)
            {
                var tint=light switch {
                    LightRig.Evening=>new Vector3(1.2f,.59f,.28f),
                    LightRig.Daylight=>new Vector3(.64f,.84f,1.13f),
                    _=>new Vector3(1.01f,.98f,.93f)
                };
                float level=face==2?1.75f:face==3?.08f:.44f;
                if(face==(light==LightRig.Evening?0:4) && i%16 is >=5 and <12 && i/16<10) level+=3.6f;
                if(face==1 && i/16<5) level+=.9f;
                pixels[3*i]=level*tint.X;pixels[3*i+1]=level*tint.Y;pixels[3*i+2]=level*tint.Z;
            }
            texture.SetHdrFaceData(face,pixels);
        }
        return texture;
    }

    void ApplyPose()
    {
        if(Scene is not {} scene || meshes.Count==0 || failed || retired)return;
        if(activeLight!=pose.Light)
        {
            if(!lights.TryGetValue(pose.Light,out var map)) lights[pose.Light]=map=EnvironmentMap(pose.Light);
            scene.Background=map;
            activeLight=pose.Light;
        }
        foreach(var (mesh,slot) in meshes)mesh.Enable=pose.Slot<0 || pose.Slot==slot;
        float yaw=pose.Orbit*MathF.PI/180,pitch=pose.Tilt*MathF.PI/180;
        var eye=new Vector3(MathF.Sin(yaw)*MathF.Cos(pitch),MathF.Sin(pitch),MathF.Cos(yaw)*MathF.Cos(pitch));
        var right=new Vector3(MathF.Cos(yaw),0,-MathF.Sin(yaw));
        var up=Vector3.Cross(eye,right);
        float aspect=(float)Math.Max(1,Bounds.Height)/(float)Math.Max(1,Bounds.Width);
        float field=MathF.Atan(.43f*MathF.Max(1,aspect)/pose.Scale);
        var center=1.95f/pose.Scale*(-pose.PanX*right+pose.PanY*up);
        MainCamera.FieldOfView=2*field*180/MathF.PI;
        MainCamera.Position=center+2.25f*eye;
        MainCamera.LookAt(center);
    }

    public void ShowPose(CameraPose next)
    {
        if(retired || failed)return;
        pose=next;
        sequence++;
        ApplyPose();
        RequestNextFrameRendering();
    }

    void Fail(Exception error)
    {
        if(retired || failed)return;
        failed=true;
        capture?.TrySetException(error);
        Dispatcher.UIThread.Post(()=>{if(!retired)present(this,error);});
    }

    protected override void OnOpenGlRender(GlInterface gl,int fb)
    {
        if(retired || failed)return;
        try
        {
            long current=sequence;
            base.OnOpenGlRender(gl,fb);
            if(failed || retired || IsContextLost || Scene==null || meshes.Count==0)return;
            Frames++;
            if(capture is {} requested && !requested.Task.IsCompleted)
            {
                var pixels=ReadSquare(gl,fb);
                Saves++;
                requested.TrySetResult(pixels);
            }
            Dispatcher.UIThread.Post(()=>{if(current==sequence && !retired && !failed)present(this,null);});
        }
        catch(Exception e){Fail(e);}
    }

    public async Task<int[]> CaptureAsync(CancellationToken ct)
    {
        if(retired || failed || IsContextLost || capture!=null || Frames==0) throw new ReadFailure("no_preview");
        capture=new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            RequestNextFrameRendering();
            return await capture.Task.WaitAsync(TimeSpan.FromSeconds(5),ct);
        }
        finally {capture=null;}
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate void BindTarget(uint kind,uint framebuffer);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate void QueryViewport(uint name,[Out] int[] values);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    delegate void Pixels(int x,int y,int w,int h,uint format,uint type,[Out] byte[] data);

    static int[] ReadSquare(GlInterface gl,int fb)
    {
        int[] bounds=new int[4];
        Marshal.GetDelegateForFunctionPointer<BindTarget>(gl.GetProcAddress("glBindFramebuffer"))(0x8D40,(uint)fb);
        Marshal.GetDelegateForFunctionPointer<QueryViewport>(gl.GetProcAddress("glGetIntegerv"))(0x0BA2,bounds);
        int width=bounds[2],height=bounds[3],size=Math.Min(width,height);
        if(size is <64 or >4096 || width>16384 || height>16384)throw new ReadFailure("render_budget");
        var data=new byte[checked(size*size*4)];
        Marshal.GetDelegateForFunctionPointer<Pixels>(gl.GetProcAddress("glReadPixels"))(
            (width-size)/2,(height-size)/2,size,size,0x1908,0x1401,data);
        using var image=SKImage.FromPixelCopy(new SKImageInfo(size,size,SKColorType.Rgba8888,SKAlphaType.Opaque),data);
        using var square=new SKBitmap(new SKImageInfo(640,640,SKColorType.Bgra8888,SKAlphaType.Opaque));
        using var canvas=new SKCanvas(square);
        canvas.Translate(0,640);
        canvas.Scale(1,-1);
        canvas.DrawImage(image,new SKRect(0,0,640,640),new SKSamplingOptions(SKFilterMode.Linear));
        var output=new int[640*640];
        Marshal.Copy(square.GetPixels(),output,0,output.Length);
        return output;
    }

    public void Retire()
    {
        retired=true;
        capture?.TrySetCanceled();
        meshes.Clear();lights.Clear();
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        try {base.OnOpenGlDeinit(gl);}
        finally {Released++;}
    }
}
