namespace SceneTrove.Modules.Search.Domain;

internal enum Finding { Match, NeedsReview, Excluded, Alternative }

internal static class ConditionEvidence
{
    internal static Finding Verdict(bool? answer) => answer switch
    {
        true => Finding.Match,
        false => Finding.Excluded,
        null => Finding.NeedsReview
    };

    internal static Finding Combine(string test, IReadOnlyList<Finding> children)
    {
        if (test == "Not") return children[0] switch
        {
            Finding.Match => Finding.Excluded,
            Finding.NeedsReview => Finding.NeedsReview,
            _ => Finding.Match
        };
        bool all = test == "All";
        Finding decisive = all ? Finding.Excluded : Finding.Match;
        if (children.Contains(decisive)) return decisive;
        if (children.Contains(Finding.NeedsReview)) return Finding.NeedsReview;
        if (children.Contains(Finding.Alternative)) return Finding.Alternative;
        return all ? Finding.Match : Finding.Excluded;
    }

    static (string Group, decimal Scale) Unit(string? value) => value?.ToLowerInvariant() switch
    {
        "mm" => ("length", 1m), "cm" => ("length", 10m), "m" => ("length", 1000m),
        "in" => ("length", 25.4m), "ft" => ("length", 304.8m),
        "mg" => ("mass", 0.001m), "g" => ("mass", 1m), "kg" => ("mass", 1000m),
        "b" => ("bytes", 1m), "kb" => ("bytes", 1000m), "mb" => ("bytes", 1000000m),
        "gb" => ("bytes", 1000000000m), "kib" => ("bytes", 1024m),
        "mib" => ("bytes", 1048576m), "gib" => ("bytes", 1073741824m),
        _ => ("custom/" + value, 1m)
    };

    internal static decimal ConvertValue(decimal quantity,string? original,string? target)
    {
        var a=Unit(original);
        var b=Unit(target);
        if(a.Group!=b.Group)throw new SceneTrove.Kernel.ReadFailure("incompatible_unit");
        return checked(quantity*a.Scale/b.Scale);
    }

    internal static bool IsLength(string? value) => Unit(value).Group == "length";

    internal static Finding Compare(string test, decimal? actual, string? actualUnit,
        decimal limit, string? requiredUnit)
    {
        var from = Unit(actualUnit);
        var requested = Unit(requiredUnit);
        if (actual == null || from.Group != requested.Group) return Finding.NeedsReview;
        decimal a = actual.Value * from.Scale;
        decimal b = limit * requested.Scale;
        return Verdict(test switch
        {
            "FieldEquals" => a == b,
            "FieldAtLeast" or "RatingAtLeast" or "SlotsAtLeast" or "WidthAtLeast" or "DepthAtLeast"
                or "HeightAtLeast" or "TrianglesAtLeast" or "MissingReferencesAtLeast" => a >= b,
            _ => a <= b
        });
    }

    internal static Finding Kind(string? actual, string expected)
    {
        if (actual is null or "" or "unknown" or "unverified") return Finding.NeedsReview;
        if (actual == expected) return Finding.Match;
        return actual is "blueprint" or "staticMesh" && expected is "blueprint" or "staticMesh"
            ? Finding.Alternative : Finding.Excluded;
    }

    internal static Finding Form(string? actual, string expected)
    {
        if (actual is not ("part" or "whole")) return Finding.NeedsReview;
        return actual == expected ? Finding.Match : Finding.Alternative;
    }
}
