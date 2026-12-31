using System.Globalization;
using System.Text;
namespace SceneTrove.Modules.Search.Domain;

public static class VectorText
{
    public static string Words(string value)
    {
        var output = new StringBuilder();
        bool lower = false;
        foreach (var rune in value.EnumerateRunes().Take(150))
        {
            if (lower && rune.Value is >= 'A' and <= 'Z') output.Append(' ');
            output.Append(rune.Value == '_' ? " " : rune.ToString());
            lower = rune.Value is >= 'a' and <= 'z';
        }
        return output.ToString().Replace("<|", "＜|", StringComparison.Ordinal);
    }
    public static string? Title(string name, string? confirmed)
    {
        string value = string.IsNullOrWhiteSpace(confirmed) ? Words(name) : confirmed;
        var title = string.Concat(value.EnumerateRunes().Take(150).Select(r =>
            Rune.IsControl(r) ? " " : r.ToString())).Trim();
        return title.Length == 0 ? null : title.Replace("<|", "＜|", StringComparison.Ordinal);
    }

    // Keep the file stem even when a person supplied a separate title. Only bounded,
    // verified catalog fields may reach the worker. No paths, notes, rights or private fields.
    public static string Body(string name, string kind, int? components, int? width, int? depth,
        int? height, string? format, string? terms, string[]? clues)
    {
        var content = Describe(name, null, kind, components, width, depth, height, null);
        if (format is { Length: > 0 and <= 16 } && format.All(char.IsAsciiLetterOrDigit))
            content += "\n" + format;
        if (!string.IsNullOrWhiteSpace(terms)) content += "\n" + terms;
        if (clues is { Length: > 0 }) content += "\n外观线索 " + Attributes(clues);
        return string.Concat(content.EnumerateRunes().Take(1200));
    }

    public static string Describe(string name, string? confirmed, string kind, int? components,
        int? x, int? y, int? z, string[]? analysis)
    {
        string text = string.IsNullOrWhiteSpace(confirmed) ? Words(name) : confirmed.Replace("<|", "＜|", StringComparison.Ordinal);
        if (components != null)
            text += (kind == "model" ? "\n网格实例数 " : "\n蓝图组件数 ") + components.Value.ToString(CultureInfo.InvariantCulture);
        if (x.HasValue && y.HasValue && z.HasValue)
            text += FormattableString.Invariant($"\nXYZ cm [{x / 10d}, {y / 10d}, {z / 10d}]");
        text = string.Concat(text.EnumerateRunes().Take(520));
        if (analysis is { Length: > 0 }) text += "\n外观线索 " + Attributes(analysis);
        return text;
    }
    public static string Attributes(IEnumerable<string> values) =>
        string.Join(" ", values.Where(v => v != "不确定")).Replace("<|", "＜|", StringComparison.Ordinal);
}
