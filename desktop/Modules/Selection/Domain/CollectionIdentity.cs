using SceneTrove.Kernel;

namespace SceneTrove.Modules.Selection.Domain;

internal static class CollectionIdentity
{
    internal static void Require(bool condition, string code = "invalid_input")
    {
        if (!condition) throw new ReadFailure(code);
    }

    internal static bool Valid(string? id) => id is { Length: >= 1 and <= 256 } &&
        id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' or ':');

    internal static string Name(string? value)
    {
        if (value is not { Length: >= 1 and <= 128 } || value.Any(char.IsControl))
            throw new ReadFailure("invalid_input");
        string normalized;
        try { normalized = value.Trim().Normalize(); }
        catch (ArgumentException) { throw new ReadFailure("invalid_input"); }
        Require(normalized.Length is >= 1 and <= 128);
        return normalized;
    }
}
