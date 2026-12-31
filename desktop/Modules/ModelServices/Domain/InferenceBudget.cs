using SceneTrove.Kernel;
namespace SceneTrove.Modules.Models.Domain;

public static class InferenceBudget
{
    public const int Dimensions = 768;
    public static bool UnitVector(float[] values)
    {
        if (values.Length != Dimensions) return false;
        double sum = 0;
        foreach (float n in values) sum += (double)n * n;
        return Math.Abs(sum - 1.0) <= 0.002;
    }

    public static void CheckBatch(bool needsImage, bool needsText, string[] texts, byte[][] images)
    {
        int size = Math.Max(texts.Length, images.Length);
        if (size is < 1 or > 8 || texts.Length != (needsText ? size : 0) ||
            images.Length != (needsImage ? size : 0) ||
            texts.Any(t => string.IsNullOrWhiteSpace(t) || t.EnumerateRunes().Count() > 2048) ||
            images.Any(png => png.Length is < 1 or > 16 * 1024 * 1024) ||
            images.Sum(png => png.Length) > 32 * 1024 * 1024)
            throw new ReadFailure("invalid_input");
    }
}
