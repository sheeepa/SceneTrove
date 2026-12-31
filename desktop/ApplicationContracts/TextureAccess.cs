using SceneTrove.Kernel;
namespace SceneTrove.ApplicationContracts;

public enum TextureChannel { Color, Rgb, Red, Green, Blue, Alpha, Normal, Orm, Occlusion, Roughness, Metallic }
public enum TextureSpace { Auto, Srgb, Linear }
public sealed record TextureSettings(TextureChannel Channel = TextureChannel.Color, bool Sphere = false,
    int Tiles = 1, TextureSpace Space = TextureSpace.Auto, bool FlipGreen = false, int Edge = 1024, int Exposure = 0);
public sealed record TextureInfo(AssetReference Asset, string Format, int Width, int Height, int Depth,
    bool Alpha, string DeclaredSpace, bool FloatingPoint);
public sealed record TextureFrame(TextureInfo Info, TextureSettings Settings, int Width, int Height, byte[] Png);
public readonly record struct TexturePixel(int X, int Y, float R, float G, float B, float? A);

public interface ITextureDocument : IDisposable
{
    TextureInfo Info { get; }
    Task<TextureFrame> RenderAsync(TextureSettings settings, CancellationToken ct);
    TexturePixel? Sample(TextureFrame frame, double u, double v);
    Task ValidateAsync(CancellationToken ct);
}

public interface ITextureAccess
{
    Task<ITextureDocument> OpenAsync(AssetReference asset, CancellationToken ct);
}
