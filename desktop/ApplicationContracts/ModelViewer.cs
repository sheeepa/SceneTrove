using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public enum MeshMode { Material, Clay, Wireframe, FaceNormals, Uv }
public enum LightRig { Studio, Daylight, Evening }
public sealed record CameraPose(float Orbit=28,float Tilt=18,float Scale=1,float PanX=0,float PanY=0,
    MeshMode Mode=MeshMode.Material, LightRig Light=LightRig.Studio, int Slot=-1);
public sealed record MeshSummary(string Name,string Format,string Unit,string Basis,int?[] Axes,double[]? Raw,
    int Triangles,int Positions,string[] Slots,string[] Maps,bool HasUv,int Textures,bool HasCustomCover,
    string Reader="compatibility",bool GeneratedNormals=false);
public sealed record RenderedView(int Width,int Height,int[] Bgra,int Visible);

// Immutable visual inputs only. Original paths, decoders and device handles stay outside the contract.
public sealed record DisplayMap(int Width,int Height,ReadOnlyMemory<byte> Rgba);
public sealed record SurfaceMaps(bool DoubleSided,DisplayMap? Color,DisplayMap? Normal,
    DisplayMap? MetalRough,DisplayMap? Occlusion);
public sealed record MeshBuffer(int Slot,ReadOnlyMemory<float> Vertices,ReadOnlyMemory<int> Indices)
{
    // XYZ position, XYZ normal, UV and the four-component glTF tangent with handedness.
    public const int Stride=12;
}
public sealed record MeshEvidence(string Reader,bool GeneratedNormals,int Instances,int[] FlatColors,
    string[] Materials,float[] Bounds);
public sealed record MaterialView(IReadOnlyList<MeshBuffer> Parts,IReadOnlyList<SurfaceMaps> Materials,
    MeshEvidence? Evidence=null);

public interface IViewedSurface
{
    Task<MaterialView?> AcquireAsync(CancellationToken ct);
    Task SaveCaptureAsync(int[] squareBgra,CancellationToken ct);
}

public interface IModelViewer
{
    Task<IModelDocument> OpenAsync(AssetReference asset,CancellationToken ct);
}

public interface IModelDocument : IAsyncDisposable
{
    MeshSummary Summary { get; }
    Task ValidateAsync(CancellationToken ct);
    Task<RenderedView> RenderAsync(CameraPose camera,int width,int height,CancellationToken ct);
    Task SetCoverAsync(CameraPose? camera,CancellationToken ct);
}
