using System.Numerics;
using SceneTrove.Kernel;
using SceneTrove.Modules.Preview.Contracts;
using SceneTrove.Modules.Preview.Domain;
namespace SceneTrove.Modules.Preview.Application;

public static class TextureRenderer
{
    public static void Check(int width, int height)
    {
        if (width is < 1 or > 16384 || height is < 1 or > 16384 || (long)width * height > 16_777_216)
            throw new ReadFailure("texture_budget");
    }

    public static (int Width, int Height) Size(ITextureSamples input, TexturePass pass)
    {
        Check(input.Width, input.Height);
        if (pass.Tiles is < 1 or > 8 || pass.Edge is < 64 or > 1536 || pass.Exposure is < -8 or > 8 ||
            pass.Component is < 0 or > 3 || !Enum.IsDefined(pass.Mode)) throw new ReadFailure("invalid_input");
        if (pass.Sphere) return (pass.Edge, pass.Edge);
        double scale = Math.Min(1d, pass.Edge / pass.Tiles / (double)Math.Max(input.Width, input.Height));
        return (Math.Max(1, (int)(input.Width * scale)) * pass.Tiles,
            Math.Max(1, (int)(input.Height * scale)) * pass.Tiles);
    }

    // The picker and the rasterizer use the same UV mapping. All coordinates refer to pixel centers.
    public static bool Locate(float u, float v, ITextureSamples input, TexturePass pass,
        out int x, out int y, out Vector3 n)
    {
        bool valid = Coordinates(u, v, input, pass, out float px, out float py, out n);
        x = Math.Min(input.Width - 1, (int)px);
        y = Math.Min(input.Height - 1, (int)py);
        return valid;
    }

    static bool Coordinates(float u, float v, ITextureSamples input, TexturePass pass,
        out float x, out float y, out Vector3 n)
    {
        n = Vector3.UnitZ;
        x = y = 0;
        if (pass.Sphere)
        {
            float nx = (u - 0.5f) / .415f, ny = (.473f - v) / .415f;
            float r = 1 - nx * nx - ny * ny;
            if (r < 0) return false;
            n = new(nx, ny, MathF.Sqrt(r));
            u = .5f + MathF.Atan2(nx, n.Z) / (2 * MathF.PI);
            v = .5f - MathF.Asin(Math.Clamp(ny, -1f, 1f)) / MathF.PI;
        }
        u *= pass.Tiles;
        v *= pass.Tiles;
        x = (u - MathF.Floor(u)) * input.Width;
        y = (v - MathF.Floor(v)) * input.Height;
        return true;
    }

    // Filter across repeating tile boundaries on the sphere. The flat view and cursor keep exact texels.
    static Vector4 Bilinear(ITextureSamples input, float x, float y, bool decodeColor)
    {
        x -= .5f;
        y -= .5f;
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float fx = x - x0, fy = y - y0;
        int x1 = (x0 + 1) % input.Width, y1 = (y0 + 1) % input.Height;
        if (x0 < 0) x0 += input.Width;
        if (y0 < 0) y0 += input.Height;
        Vector4 Pixel(int x, int y)
        {
            var p = input.At(x, y);
            return decodeColor ? new Vector4(TextureLight.ToLinear(new(p.X,p.Y,p.Z)), p.W) : p;
        }
        return Vector4.Lerp(Vector4.Lerp(Pixel(x0,y0), Pixel(x1,y0), fx),
            Vector4.Lerp(Pixel(x0,y1), Pixel(x1,y1), fx), fy);
    }

    static Vector3 Backdrop(float u, float v)
    {
        float dx = (u - .51f) * 3.85f, dy = (v - .89f) * 22f;
        float shadow = MathF.Exp(-dx * dx - dy * dy);
        float depth = .105f + .03f * v + .085f * (1 - u) - .12f * shadow;
        return new(depth, depth, depth + .008f);
    }

    static Vector3 Paint(TexturePass pass, Vector4 sample, Vector3 n, int x, int y)
    {
        var rgb = new Vector3(sample.X, sample.Y, sample.Z);
        float ao = 1, rough = .46f, metal = 0;
        var baseColor = TextureLight.SampleBase;
        switch (pass.Mode)
        {
            case SurfaceMode.Color:
            case SurfaceMode.OpaqueColor:
                baseColor = pass.Linear ? rgb : TextureLight.ToLinear(Vector3.Clamp(rgb, Vector3.Zero, Vector3.One));
                baseColor = Vector3.Clamp(baseColor, Vector3.Zero, new Vector3(65504)) * MathF.Pow(2, pass.Exposure);
                if (!pass.Sphere)
                {
                    if (pass.ToneMap) baseColor = TextureLight.Tone(baseColor);
                    if (pass.Mode == SurfaceMode.Color && sample.W < 1)
                    {
                        float background = ((x / 12 + y / 12) & 1) == 0 ? .042f : .11f;
                        baseColor = Vector3.Lerp(new Vector3(background), baseColor, Math.Clamp(sample.W, 0, 1));
                    }
                    return TextureLight.ToDisplay(Vector3.Min(Vector3.One, baseColor));
                }
                break;
            case SurfaceMode.Normal:
                var normal = TextureLight.Normal(rgb, pass.FlipGreen);
                if (!pass.Sphere) return normal * .5f + new Vector3(.5f);
                n = TextureLight.ToWorld(n, normal);
                break;
            case SurfaceMode.Channel:
                float value = Math.Clamp(sample[pass.Component], 0, 1);
                if (!pass.Sphere) return new(value);
                baseColor = new(value);
                break;
            case SurfaceMode.Orm:
                if (!pass.Sphere) return rgb;
                ao = sample.X; rough = sample.Y; metal = sample.Z;
                break;
            case SurfaceMode.Occlusion:
                if (!pass.Sphere) return new(sample.X);
                ao = sample.X;
                break;
            case SurfaceMode.Roughness:
                if (!pass.Sphere) return new(sample.Y);
                rough = sample.Y;
                break;
            case SurfaceMode.Metallic:
                if (!pass.Sphere) return new(sample.Z);
                metal = sample.Z;
                break;
        }
        return TextureLight.Shade(n, baseColor, ao, rough, metal);
    }

    public static TexturePixels Render(ITextureSamples input, TexturePass pass, CancellationToken ct)
    {
        var (width, height) = Size(input, pass);
        ct.ThrowIfCancellationRequested();
        byte[] result = GC.AllocateUninitializedArray<byte>(width * height * 4);
        bool decode = pass.Sphere && !pass.Linear && pass.Mode is SurfaceMode.Color or SurfaceMode.OpaqueColor;
        var shade = decode ? pass with { Linear = true } : pass;
        static byte Quantize(float x) => (byte)(Math.Clamp(x, 0f, 1f) * 255 + .5f);
        for (int y = 0; y < height; y++)
        {
            ct.ThrowIfCancellationRequested();
            float v = (y + .5f) / height;
            for (int x = 0; x < width; x++)
            {
                float u = (x + .5f) / width;
                Vector3 color;
                if (!Coordinates(u, v, input, pass, out float sx, out float sy, out var normal))
                    color = Backdrop(u, v);
                else if (!pass.Sphere)
                    color = Paint(pass, input.At((int)sx, (int)sy), normal, x, y);
                else
                {
                    var texel = Bilinear(input, sx, sy, decode);
                    color = Paint(shade, texel, normal, x, y);
                    float cover = Math.Clamp(normal.Z * normal.Z * width * .2075f + .5f, 0f, 1f);
                    if (pass.Mode == SurfaceMode.Color) cover *= Math.Clamp(texel.W, 0, 1);
                    if (cover < 1) color = Vector3.Lerp(Backdrop(u, v), color, cover);
                }
                int offset = (y * width + x) * 4;
                result[offset] = Quantize(color.X);
                result[offset + 1] = Quantize(color.Y);
                result[offset + 2] = Quantize(color.Z);
                result[offset + 3] = 255;
            }
        }
        return new(width, height, result);
    }
}
