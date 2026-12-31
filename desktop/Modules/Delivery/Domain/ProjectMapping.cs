namespace SceneTrove.Modules.Delivery.Domain;

internal static class ProjectMapping
{
    internal static bool Relative(string? key)=>key is {Length:>0 and <=1024} &&
        !key.Any(char.IsControl) && key.IndexOfAny(['\\',':','?','*','"','<','>','|'])<0 &&
        key.Split('/').All(part=>part.Length is >0 and <=200 && !part.EndsWith('.') && part.Trim()==part);

    internal static bool Native(string kind)=>kind is "uasset" or "umap" or "uexp" or "ubulk" or "uptnl";

    internal static bool VersionPair(string? text,out (int Major,int Minor) pair)
    {
        pair=default;
        if(string.IsNullOrWhiteSpace(text))return false;
        string value=text.Split(['-','+'])[0];
        if(!System.Version.TryParse(value,out var parsed))return false;
        pair=(parsed.Major,parsed.Minor);
        return true;
    }

    internal static bool Same(string first,string second)=>StringComparer.OrdinalIgnoreCase.Equals(
        first.Normalize(),second.Normalize());
}
