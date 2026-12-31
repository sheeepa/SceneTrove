namespace SceneTrove.Modules.Relations.Domain;

// Content roots determine physical identity independently of the display pack.
// A header can disambiguate nested Content directories but never grant access outside a source.
internal sealed record PhysicalPackage(string Prefix, string Name)
{
    public static PhysicalPackage? Resolve(string key, string sourceRoot, string? header,
        IReadOnlyDictionary<string, string> plugins)
    {
        if (!RelationKeys.Unreal(key) || !RelationKeys.Safe(key)) return null;
        string[] parts = key[..key.LastIndexOf('.')].Split('/');
        var choices = new List<PhysicalPackage>();
        for (int i = 0; i < parts.Length; ++i)
        {
            var leaf = i == 0 ? sourceRoot : parts[i - 1];
            if (!leaf.Equals("Content", StringComparison.OrdinalIgnoreCase)) continue;
            string prefix = string.Join('/', parts[..i]);
            string owner = string.Join('/', parts[..Math.Max(0, i - 1)]);
            var mount = "Game";
            if (i > 0 && plugins.TryGetValue(owner, out var plugin))
            {
                if (plugin.Length == 0) continue;
                mount = plugin;
            }
            else if (i >= 3 && parts[..(i - 2)].Any(s => s.Equals("Plugins", StringComparison.OrdinalIgnoreCase)))
                continue; // No verified descriptor for this physical plugin.
            var path = "/" + mount + "/" + string.Join('/', parts[i..]);
            if (!path.Contains('.')) choices.Add(new(prefix, path));
        }
        if (!string.IsNullOrWhiteSpace(header) && !header.Equals("None", StringComparison.OrdinalIgnoreCase))
            choices.RemoveAll(c => !c.Name.Equals(header, StringComparison.OrdinalIgnoreCase));
        return choices.Count == 1 ? choices[0] : null;
    }

    public string PhysicalKey(string package)
    {
        int slash = package.IndexOf('/', 1);
        if (slash <= 1 || !package.StartsWith('/') || package.Contains('.') ||
            !package[..slash].Equals(Name[..Name.IndexOf('/', 1)], StringComparison.OrdinalIgnoreCase) ||
            !RelationKeys.Safe(package[1..])) return "";
        return Prefix.Length == 0 ? package[(slash + 1)..] : Prefix + package[slash..];
    }
}
