using SceneTrove.Kernel;

namespace SceneTrove.Modules.Metadata.Contracts;

// Source pack IDs remain local visibility boundaries. Product membership may span several.
public sealed record ProductProfile(string Id,string SourcePack,string Name,string[] Tags,string? Description,string? Author,
    string? Vendor,string? Source,string? License,string? Evidence,string? Acquired,string? Notes);
public sealed record SourceMembership(string Pack,string? Product);
public sealed record MemberChoice(AssetReference Item,string SourcePack,bool Fixed,string? Product,string[] Exclusions,bool NoDescription);
public sealed record ProductState(ProductProfile[] Products,SourceMembership[] Origins,MemberChoice[] Choices)
{
    public static ProductState Empty=>new([],[],[]);
}
public sealed record ProductBook(long Version,string Library,ProductState Current,ProductState? Undo,
    string Actor,string Scope,string LastOperation,AssetReference? Anchor,string Affected)
{
    public static ProductBook Empty=>new(0,"",ProductState.Empty,null,"","","",null,"");
}
public interface ICommonMetadata
{
    void CheckTerms(CatalogStamp stamp,MetadataBook candidate,CancellationToken ct);
    Func<MetadataEntry,MetadataEntry> Projection(CatalogStamp stamp,CancellationToken ct);
}

public sealed record ProductValues(ProductProfile? Profile,MemberChoice? Choice,string[] Tags,string? Description);
