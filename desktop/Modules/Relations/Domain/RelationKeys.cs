using SceneTrove.Kernel;

namespace SceneTrove.Modules.Relations.Domain;

internal static class RelationKeys
{
    public const int MaxEdges = 512;
    public const int MaxNodes = 128;
    public const int MaxPeers = 48;
    public const int MaxChoices = 128;
    public const int MaxFile = 48 << 20;
    public const long MaxBytes = 128 << 20;
    public static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
    public static bool Token(string? value) => value is { Length: 32 } && value.All(char.IsAsciiHexDigitLower) &&
        Guid.TryParseExact(value, "N", out var id) && id != Guid.Empty;

    public static bool Safe(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 1024 ||
            key.IndexOfAny(['\\', ':', '?', '#', '*', '"', '<', '>', '|']) >= 0 ||
            key.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format)) return false;
        var parts = key.Split('/');
        if (parts.Length > 32) return false;
        foreach (string part in parts)
        {
            if (part is "" or "." or ".." || part.Length > 200 || part.EndsWith(' ') || part.EndsWith('.')) return false;
            var name = part.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (name is "CON" or "AUX" or "PRN" or "NUL" or "CONIN$" or "CONOUT$" ||
                name.Length == 4 && name[..3] is "LPT" or "COM" && "0123456789¹²³".Contains(name[3])) return false;
        }
        return true;
    }

    public static string Leaf(string key) => key[(key.LastIndexOf('/') + 1)..];

    public static string Extension(string key)
    {
        var name = Leaf(key);
        return name.LastIndexOf('.') is var dot && dot > 0 ? name[(dot + 1)..].ToLowerInvariant() : "";
    }

    public static bool Image(string key) => Extension(key) is "png" or "jpg" or "jpeg" or "tga" or "hdr" or "exr";
    public static bool Reusable(string key) => Image(key) || Extension(key) is "mtl" or "bin";
    public static bool Unreal(string key) => Extension(key) is "uasset" or "umap";
    public static bool Same(string? first, string? second) =>
        Digest(first) && string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    // Substitute only the physical file. Preserve the original relative layout without rewriting source bytes.
    public static string Rebase(string owner, string relativeTarget, string placedOwner)
    {
        if (!Safe(owner) || !Safe(relativeTarget) || !Safe(placedOwner)) throw new ReadFailure("unsafe_path");
        var path = owner.Split('/')[..^1];
        var target = relativeTarget.Split('/');
        int common = 0;
        while (common < path.Length && common < target.Length && path[common] == target[common]) ++common;
        var destination = placedOwner.Split('/')[..^1];
        int parents = path.Length - common;
        if (parents > destination.Length) throw new ReadFailure("unsafe_path");
        var key = string.Join('/', destination[..(destination.Length - parents)].Concat(target[common..]));
        return Safe(key) ? key : throw new ReadFailure("unsafe_path");
    }
}
