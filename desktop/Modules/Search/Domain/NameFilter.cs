namespace SceneTrove.Modules.Search.Domain;

public enum Visibility { Included, Excluded, Unknown, TooTall }

public sealed record NameFilter(string Text,string? Type,int? Maximum,bool Strict,bool NoParts)
{
    public Visibility Match(string title,string key,string kind,string form,int? height)
    {
        if (Type!=null && Type!=kind || NoParts && form=="part" ||
            Text.Length!=0 && !title.Contains(Text,StringComparison.OrdinalIgnoreCase) &&
            !key.Contains(Text,StringComparison.OrdinalIgnoreCase)) return Visibility.Excluded;
        if (NoParts && form=="unknown" || Maximum!=null && height==null) return Visibility.Unknown;
        if (Maximum!=null && (height>Maximum || Strict && height==Maximum)) return Visibility.TooTall;
        return Visibility.Included;
    }
}
