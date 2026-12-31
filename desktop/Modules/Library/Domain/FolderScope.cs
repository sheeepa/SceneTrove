using SceneTrove.Kernel;
namespace SceneTrove.Modules.Library.Domain;

public static class FolderScope
{
    public static bool Contains(string folder, string key) => folder.Length == 0 || key == folder ||
        key.StartsWith(folder + "/", StringComparison.Ordinal);
    public static bool Valid(string? key) => !string.IsNullOrWhiteSpace(key) && key.Length <= 4096 &&
        key.Split('/').All(part => part is not ("" or ".." or ".") && !part.EndsWith(' ') && !part.EndsWith('.') &&
            !part.Contains(':') && !part.Contains('\\') && !part.Any(char.IsControl));
    public static void Require(string key)
    {
        if (!Valid(key)) throw new ReadFailure("unsafe_path");
    }
}
