using SceneTrove.Kernel;

namespace SceneTrove.Modules.Metadata.Contracts;

public sealed record AliasEntry(string Tag, string Alias);
public sealed record TypedField(string Name, string Kind, string? Text, decimal? Number, string? Unit, string[] Choices);
public sealed record Proposal(string Id, string Model, string? Title, string? Category, string? Description,
    string[] Tags, string State);
public sealed record MetadataEntry(AssetReference Asset, string[] Tags, AliasEntry[] Aliases, string? Color,
    int? Rating, string? Note, TypedField[] Fields, string? Title, string? Category, string? Description,
    Proposal[] Suggestions, string[] Manual)
{
    public static MetadataEntry Blank(AssetReference asset) =>
        new(asset, [], [], null, null, null, [], null, null, null, [], []);
}

public sealed record MetadataEdit(string[] AddTags, string[] RemoveTags, AliasEntry[] Aliases,
    string[] RemoveAliases, string? Color, int? Rating, string? Note, TypedField[] Fields,
    string[] RemoveFields, string? Title, string? Category, string? Description);

/// <summary>Persist per library, never mixed with generated previews or model cache.</summary>
public sealed record MetadataBook(long Version, string LibraryId, MetadataEntry[] Rows, MetadataEntry[] Undo,
    string LastOperation, string LastDigest)
{
    public static MetadataBook Empty => new(0, "", [], [], "", "");
}

public interface IMetadataStore
{
    Task<MetadataBook> ReadMetadataAsync(CatalogStamp scope, CancellationToken ct);
    // The one writer checks the scope AND prior Version in the same transaction.
    Task SaveMetadataAsync(CatalogStamp scope, long expectedVersion, MetadataBook next, CancellationToken ct);
}

public interface IMetadataRules
{
    void Validate(MetadataBook book, string libraryId);
    MetadataEntry Edit(MetadataEntry current, MetadataEdit edit);
    MetadataEntry Suggest(MetadataEntry current, Proposal suggestion);
    MetadataEntry Decide(MetadataEntry current, string proposalId, bool accept);
    MetadataBook Next(MetadataBook current, string libraryId, MetadataEntry[] changes, string operation,
        string digest, bool undo);
}
