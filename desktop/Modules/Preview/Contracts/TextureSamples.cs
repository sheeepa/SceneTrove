using System.Numerics;
namespace SceneTrove.Modules.Preview.Contracts;

// Unassociated source values. Sampling is independent of UI resolution, display transfer and alpha.
public interface ITextureSamples
{
    int Width { get; }
    int Height { get; }
    Vector4 At(int x, int y);
}

public enum SurfaceMode { Color, OpaqueColor, Channel, Normal, Orm, Occlusion, Roughness, Metallic }
public readonly record struct TexturePass(SurfaceMode Mode, int Component, bool Sphere, int Tiles, bool Linear,
    bool ToneMap, bool FlipGreen, int Edge, int Exposure);
public sealed record TexturePixels(int Width, int Height, byte[] Rgba);
