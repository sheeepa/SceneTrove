using SceneTrove.Kernel;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Modules.Search.Domain;
using static SceneTrove.Modules.Search.Domain.ConditionEvidence;

namespace SceneTrove.Modules.Search.Application;

public sealed class ConditionPolicy : IConditionPolicy
{
    public static decimal ConvertField(decimal value,string? original,string? target)=>
        ConvertValue(value,original,target);

    static void Require(bool condition)
    {
        if (!condition) throw new ReadFailure("invalid_condition");
    }

    static bool Text(string? value, int maximum) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maximum &&
        !value.Any(char.IsControl) && value == value.Trim();

    public EvidenceNeeds Validate(SearchCondition filter)
    {
        int nodes = 0;
        bool facts = false, extras = false;
        void ValidateNode(SearchCondition node, int level)
        {
            if (node is null || node.Children is not { Length: <= 32 } || level > 8 || ++nodes > 128)
                throw new ReadFailure("invalid_condition");
            bool group = node.Test is "All" or "Any" or "Not";
            if (group)
            {
                Require(node.Value == null && node.Number == null && node.Unit == null && node.Field == null &&
                    (node.Test == "Not" ? node.Children.Length == 1 : node.Children.Length > 0));
                foreach (var child in node.Children) ValidateNode(child, level + 1);
                return;
            }
            Require(node.Children.Length == 0);
            bool custom = node.Test is "FieldEquals" or "FieldAtMost" or "FieldAtLeast";
            Require(custom ? Text(node.Field, 64) : node.Field == null);
            bool numeric = node.Number is >= -1_000_000_000_000m and <= 1_000_000_000_000m &&
                node.Value == null && (node.Unit == null || Text(node.Unit, 24));
            bool text = Text(node.Value, 1024) && node.Number == null && node.Unit == null;
            facts |= node.Test is "WidthAtMost" or "DepthAtMost" or "TrianglesAtMost" or "SlotsAtLeast"
                or "MissingReferencesAtMost" or "WidthAtLeast" or "DepthAtLeast" or "TrianglesAtLeast"
                or "SlotsAtMost" or "MissingReferencesAtLeast";
            extras |= node.Test is "Favorite" or "LicenseVerified";
            Require(node.Test switch
            {
                "NameContains" or "NoteContains" or "CategoryEquals" or "CategoryUnder" or "VisualExclusion" => text,
                "KindEquals" => text && node.Value is "blueprint" or "staticMesh" or "image" or "model"
                    or "material" or "texture" or "map" or "skeletalMesh",
                "FormEquals" => text && node.Value is "whole" or "part",
                "Tag" => text && node.Value!.Length <= 256 && !node.Value.Contains('\\') &&
                    node.Value.Split('/') is { Length: <= 8 } tags && tags.All(t => Text(t, 64) && t is not ("." or "..")),
                "ColorEquals" => text && node.Value is { Length: 7 } color &&
                    color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit),
                "WidthAtMost" or "HeightAtMost" or "DepthAtMost" or "WidthAtLeast" or "HeightAtLeast"
                    or "DepthAtLeast" => numeric && node.Number > 0 && IsLength(node.Unit),
                "RatingAtLeast" or "RatingAtMost" or "TrianglesAtMost" or "SlotsAtLeast" or "MissingReferencesAtMost"
                    or "TrianglesAtLeast" or "SlotsAtMost" or "MissingReferencesAtLeast" =>
                    numeric && node.Unit == null && node.Number >= 0 && node.Number % 1 == 0 &&
                    (node.Test is not ("RatingAtLeast" or "RatingAtMost") || node.Number is >= 1 and <= 5),
                "FieldAtMost" or "FieldAtLeast" => numeric,
                "FieldEquals" => numeric || text,
                "Favorite" or "LicenseVerified" or "Whole" =>
                    node.Value == null && node.Number == null && node.Unit == null,
                _ => false
            });
        }
        ValidateNode(filter, 1);
        return new(facts, extras);
    }

    static bool EqualsName(string? text, string? value) =>
        string.Equals(text, value, StringComparison.OrdinalIgnoreCase);

    static Finding Field(SearchCondition condition, EvidenceRow data)
    {
        var field = data.Metadata.Fields.SingleOrDefault(f => EqualsName(f.Name, condition.Field));
        if (field == null) return Finding.NeedsReview;
        if (condition.Number is { } number)
            return Compare(condition.Test, field.Number, field.Unit, number, condition.Unit);
        return field.Text == null ? Finding.NeedsReview : Verdict(EqualsName(field.Text, condition.Value));
    }

    static Finding Leaf(SearchCondition c, EvidenceRow data)
    {
        var item = data.Item;
        var notes = data.Metadata;
        var value = c.Value!;
        var number = c.Number ?? 0;
        return c.Test switch
        {
            "Tag" => Verdict(notes.Tags.Any(t => EqualsName(t, value) ||
                t.StartsWith(value + "/", StringComparison.OrdinalIgnoreCase)) ||
                notes.Aliases.Any(a => EqualsName(a.Alias, value))),
            "NameContains" => Verdict(item.Name.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                notes.Title?.Contains(value, StringComparison.OrdinalIgnoreCase) == true),
            "NoteContains" => Verdict(notes.Note?.Contains(value, StringComparison.OrdinalIgnoreCase)),
            "CategoryUnder" => notes.Category == null ? Finding.NeedsReview : Verdict(EqualsName(notes.Category,value) ||
                notes.Category.StartsWith(value+"/",StringComparison.OrdinalIgnoreCase)),
            "CategoryEquals" => notes.Category == null ? Finding.NeedsReview : Verdict(EqualsName(notes.Category, value)),
            "ColorEquals" => notes.Color == null ? Finding.NeedsReview : Verdict(EqualsName(notes.Color, value)),
            "KindEquals" => Kind(item.Kind, value),
            "Whole" => Form(item.Form, "whole"),
            "FormEquals" => Form(item.Form, value),
            "WidthAtMost" or "WidthAtLeast" => Compare(c.Test, data.Facts?.WidthMm, "mm", number, c.Unit),
            "DepthAtMost" or "DepthAtLeast" => Compare(c.Test, data.Facts?.DepthMm, "mm", number, c.Unit),
            "HeightAtMost" or "HeightAtLeast" => Compare(c.Test, item.HeightMm, "mm", number, c.Unit),
            "TrianglesAtMost" or "TrianglesAtLeast" => Compare(c.Test, data.Facts?.Triangles, null, number, null),
            "SlotsAtLeast" or "SlotsAtMost" => Compare(c.Test, data.Facts?.MaterialSlots, null, number, null),
            "MissingReferencesAtMost" or "MissingReferencesAtLeast" => Compare(c.Test, data.Facts?.MissingReferences, null, number, null),
            "RatingAtLeast" or "RatingAtMost" => Compare(c.Test, notes.Rating, null, number, null),
            "FieldEquals" or "FieldAtMost" or "FieldAtLeast" => Field(c, data),
            "Favorite" => Verdict(data.Favorite),
            "LicenseVerified" => Verdict(data.LicenseVerified),
            // An absent tag, a high embedding score or a missing photo cannot establish a negative visual fact.
            "VisualExclusion" => Finding.NeedsReview,
            _ => throw new ReadFailure("invalid_condition")
        };
    }

    static (Finding Decision, string[] Reasons) Visit(SearchCondition filter, EvidenceRow row)
    {
        if (filter.Children.Length == 0)
        {
            var finding = Leaf(filter, row);
            return (finding, finding == Finding.Match ? [] : [filter.Test]);
        }
        var results = filter.Children.Select(child => Visit(child, row)).ToArray();
        var decision = Combine(filter.Test, results.Select(r => r.Decision).ToArray());
        if (decision == Finding.Match) return (decision, []);
        if (filter.Test == "Not" && decision == Finding.Excluded)
            return (decision, ["Not." + filter.Children[0].Test]);
        var reasons = results.Where(r => r.Decision != Finding.Match)
            .SelectMany(r => r.Reasons).Distinct(StringComparer.Ordinal).ToArray();
        return (decision, reasons);
    }

    public Assessment Evaluate(SearchCondition filter, EvidenceRow row)
    {
        Validate(filter);
        var (decision, reasons) = Visit(filter, row);
        return new(decision.ToString(), reasons);
    }
}
