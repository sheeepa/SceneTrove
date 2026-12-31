using System.Numerics;
namespace SceneTrove.Modules.Preview.Domain;

// Deterministic studio illumination for a static material sample, not a host material import.
public static class TextureLight
{
    static readonly Vector3 Key = Vector3.Normalize(new(-0.55f, 0.78f, 0.64f));
    static readonly Vector3 Fill = Vector3.Normalize(new(0.8f, 0.24f, 0.42f));
    static readonly Vector3 Rim = Vector3.Normalize(new(0.56f, 0.84f, -0.52f));
    static readonly Vector3 Dielectric = new(0.04f);
    static readonly Vector3 Neutral = new(0.44f, 0.43f, 0.415f);
    public static Vector3 SampleBase => Neutral;

    public static float Linear(float encoded) =>
        encoded <= 0.04045f ? encoded / 12.92f : MathF.Pow((encoded + 0.055f) / 1.055f, 2.4f);
    public static float Display(float linear) =>
        linear <= 0.0031308f ? linear * 12.92f : 1.055f * MathF.Pow(linear, 1 / 2.4f) - 0.055f;
    public static Vector3 ToDisplay(Vector3 c) => new(Display(c.X), Display(c.Y), Display(c.Z));
    public static Vector3 ToLinear(Vector3 c) => new(Linear(c.X), Linear(c.Y), Linear(c.Z));
    public static Vector3 Tone(Vector3 value)
    {
        value = Vector3.Max(value, Vector3.Zero);
        return value / (Vector3.One + value);
    }

    public static Vector3 Normal(Vector3 rgb, bool flipGreen)
    {
        var n = Vector3.Clamp(rgb, Vector3.Zero, Vector3.One) * 2 - Vector3.One;
        if (flipGreen) n.Y = -n.Y;
        return n.LengthSquared() < 1e-8f ? Vector3.UnitZ : Vector3.Normalize(n);
    }

    public static Vector3 ToWorld(Vector3 normal, Vector3 local)
    {
        var tangent = new Vector3(normal.Z, 0, -normal.X);
        tangent = tangent.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(tangent);
        return Vector3.Normalize(tangent * local.X + Vector3.Cross(normal, tangent) * local.Y + normal * local.Z);
    }

    static float Fifth(float n) => n * n * n * n * n;
    static float Bound(float value) => Math.Clamp(value, 0f, 1f);
    static Vector3 Fresnel(Vector3 f0, float cosine) => f0 + (Vector3.One - f0) * Fifth(1 - Bound(cosine));

    static Vector3 Lobe(Vector3 n, Vector3 light, Vector3 diffuse, Vector3 f0, float rough)
    {
        float nl = Bound(Vector3.Dot(n, light));
        if (nl <= 0) return Vector3.Zero;
        float nv = Math.Max(0.001f, n.Z);
        var h = Vector3.Normalize(light + Vector3.UnitZ);
        float nh = Bound(Vector3.Dot(n, h));
        float alpha = rough * rough;
        float denominator = nh * nh * (alpha * alpha - 1) + 1;
        float distribution = alpha * alpha / (MathF.PI * denominator * denominator);
        float k = (rough + 1) * (rough + 1) / 8f;
        float visibility = 0.25f / ((nl * (1 - k) + k) * (nv * (1 - k) + k));
        var reflection = Fresnel(f0, h.Z);
        return nl * ((Vector3.One - reflection) * diffuse / MathF.PI + reflection * (distribution * visibility));
    }

    public static Vector3 Shade(Vector3 normal, Vector3 baseColor, float ao, float roughness, float metallic)
    {
        float metal = Bound(metallic), rough = Math.Clamp(roughness, 0.10f, 1);
        Vector3 baseClamped = Vector3.Clamp(baseColor, Vector3.Zero, Vector3.One);
        var diffuse = baseClamped * (1 - metal);
        var f0 = Vector3.Lerp(Dielectric, baseClamped, metal);
        var env = Vector3.Lerp(new(0.13f, 0.12f, 0.10f), new(0.42f, 0.45f, 0.50f), normal.Y * 0.5f + 0.5f);
        var reflected = Vector3.Reflect(-Vector3.UnitZ, normal);
        float highlight = MathF.Pow(Bound(Vector3.Dot(reflected, Key)), 4 + 34 * (1 - rough));
        var light = Bound(ao) * (diffuse * env + Fresnel(f0, normal.Z) *
            (env * (0.6f + 0.4f * normal.Y) + new Vector3(1.8f * (1 - rough) * highlight)));
        light += Lobe(normal, Key, diffuse, f0, rough) * new Vector3(2.7f, 2.51f, 2.25f);
        light += Lobe(normal, Fill, diffuse, f0, rough) * new Vector3(0.42f, 0.55f, 0.75f);
        light += Lobe(normal, Rim, diffuse, f0, rough) * new Vector3(1.10f, 1.17f, 1.35f);
        return ToDisplay(Tone(light));
    }
}
