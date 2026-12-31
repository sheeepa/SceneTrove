namespace SceneTrove.Modules.Validation.Domain;

/// <summary>Numeric values keep their original units. Missing is distinct from zero.</summary>
public static class NumericCheck
{
    public static bool Admits(string field, uint low, uint high) =>
        low <= high && high <= int.MaxValue && field is
            "widthMm" or "depthMm" or "heightMm" or "triangles" or "slots" or "widthPx" or "heightPx";

    public static string Outcome(uint low, uint high, bool required, uint? value) => value switch
    {
        null => required ? "unknown" : "skip",
        uint measured when measured > high => "high",
        uint measured when measured < low => "low",
        _ => "ok"
    };
}
