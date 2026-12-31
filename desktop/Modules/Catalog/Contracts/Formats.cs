namespace SceneTrove.Modules.Catalog.Contracts;

/// <summary>Evidence for one already authorized file. Key is relative to the selected root.</summary>
public sealed record FormatFile(string Key, long Bytes, string Sha256);
public sealed record FormatRequest(FormatFile Primary, bool Preview = true);

/// <summary>
/// Only the trusted source adapter can resolve keys. A null lookup means that a companion
/// is unavailable. Keep the original handles and ancestor identities pinned for the entire
/// request, then check scope, revisions and file identity before committing any observation.
/// </summary>
public interface IFormatInputs
{
    ValueTask<FormatFile?> FindAsync(string key, CancellationToken ct);
    ValueTask<int> ReadAsync(FormatFile file, long offset, Memory<byte> buffer, CancellationToken ct);
}

public sealed record FormatLabel(string Role, string Label);
public sealed record FormatDependency(string Role, string Key, bool Available, string? Sha256, long? Bytes,
    string? OwnerKey = null);
public sealed record UnrealMetadata(string Raw, string Registered, string Exported, string Engine,
    int Ue4, int Ue5, int Names, int Imports, int Exports, int Registrations, string[] Hard, string[] Soft,
    int Components, bool Scripted, Dictionary<string, string> Tags, string[] Meshes);

public sealed record FormatObservation(string Status, string Format, string Kind, string Version,
    string Unit, string Basis, int?[] XyzMm, double[]? Raw, uint? Triangles, uint? Instances,
    uint? Slots, uint? Lods, int? Width, int? Height, int? Depth, bool? Alpha, string Space,
    FormatLabel[] Parts, FormatDependency[] References, UnrealMetadata? Unreal, string PreviewReason,
    byte[]? PreviewPng,ImageSwatch? Swatch=null,string? Reader=null);

public sealed record ImageSwatch(string Hex,string Family,string Space,string Version,string InputSha256);
public interface IImageInspector
{
    bool Supports(string format);
    Task<FormatObservation> InspectAsync(FormatRequest request,string format,byte[] input,CancellationToken ct);
}

public sealed record PixelLayout(int Width,int Height,int Depth,bool Alpha,string Space,string Layout);
public sealed record DecodedPixels(PixelLayout Info,byte[] Samples);
public interface ISourcePixels
{
    Task<DecodedPixels> ReadAsync(string format,byte[] input,CancellationToken ct);
}

public sealed record ViewportResult(byte[] Scene, FormatDependency[] Dependencies);
public interface IViewportReader
{
    Task<ViewportResult> ReadMeshAsync(FormatFile primary,IFormatInputs inputs,CancellationToken ct);
}

public interface IFormatInspector
{
    string? ExpectedReader(string key)=>null;
    Task<FormatObservation> InspectAsync(FormatRequest request, IFormatInputs inputs, CancellationToken ct);
}

/// <summary>Four explicit sources, one each for AO, roughness, metallic and alpha.
/// A read has a zero-based input and component (RGBA). Other modes are zero, one and drop (alpha only).</summary>
public sealed record FormatChannel(string Mode, int Pick = 0, int Component = 0);
public sealed record FormatChannelRequest(FormatFile[] Inputs, FormatChannel[] Channels,
    bool LinearConfirmed, string Layout = "ORM", bool Resize = false, bool InvertGloss = false,
    int MaxEdge = 4096);

public sealed record FormatChannelOutput(string Extension, string Sha256, byte[] Data,
    byte[] BeforePng, byte[] AfterPng, string Note);

/// <summary>In-memory transformation only. Workshop decides if a copy can be published.</summary>
public interface IFormatChannels
{
    Task<FormatChannelOutput> ComposeAsync(FormatChannelRequest request, IFormatInputs inputs, CancellationToken ct);
}
