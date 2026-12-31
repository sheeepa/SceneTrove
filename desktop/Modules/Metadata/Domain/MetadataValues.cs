using System.Globalization;
using System.Text;
using SceneTrove.Kernel;

namespace SceneTrove.Modules.Metadata.Domain;

internal static class MetadataValues
{
    internal static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    internal static void Require(bool condition, string code = "invalid_input")
    {
        if (!condition) throw new ReadFailure(code);
    }

    internal static string Key(string text)
    {
        Require(text is { Length: >= 1 and <= 256 } && text.All(c =>
            char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or ':'));
        return text;
    }

    internal static string? Text(string? text, int limit, bool multiline = false)
    {
        if (text is null) return null;
        Require(text.Length <= limit && !text.Any(c =>
            (char.IsControl(c) && !(multiline && c is '\r' or '\n' or '\t')) ||
            char.GetUnicodeCategory(c) == UnicodeCategory.Format));
        string value;
        try { value = text.Normalize(NormalizationForm.FormC).Trim(); }
        catch (ArgumentException) { throw new ReadFailure("invalid_input"); }
        Require(value.Length <= limit);
        return value.Length == 0 ? null : value;
    }

    internal static string Required(string? text, int limit) =>
        Text(text, limit) ?? throw new ReadFailure("invalid_input");

    internal static string Tag(string? text)
    {
        string[] segments = Required(text, 256).Split('/');
        Require(segments.Length <= 8);
        for (int i = 0; i < segments.Length; i++)
        {
            segments[i] = Required(segments[i], 64);
            Require(segments[i] is not ("." or "..") && !segments[i].Contains('\\'));
        }
        return string.Join('/', segments);
    }

    internal static string? Color(string? text)
    {
        string? color = Text(text, 7);
        Require(color == null || color.Length == 7 && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit));
        return color?.ToUpperInvariant();
    }

    internal static void Size<T>(T[]? values, int maximum)
    {
        Require(values != null && values.Length <= maximum && !values.Any(x => x is null));
    }

    internal static void Unique(IEnumerable<string> values, string code = "invalid_input")
    {
        var seen = new HashSet<string>(Names);
        Require(values.All(seen.Add), code);
    }

    internal static bool ValidNumber(decimal? number) => number is >= -1_000_000_000_000m and <= 1_000_000_000_000m;

    internal static void ValidReference(AssetReference reference, string library)
    {
        Require(reference.LibraryId == library, "not_available");
        Key(reference.AssetId);
        Key(reference.Revision);
    }
}
