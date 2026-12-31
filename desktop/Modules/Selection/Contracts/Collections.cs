using SceneTrove.Kernel;

namespace SceneTrove.Modules.Selection.Contracts;

// The application decodes Filter as a versioned, typed search condition. Selection
// owns its saved definition and the original stable scope, never its current membership.
public sealed record CollectionEntry(string Id, string Name, string Filter, string[]? PackIds);
public sealed record CollectionBook(long Version, string LibraryId, CollectionEntry[] Rows,
    string LastOperation, string LastDigest)
{
    public static CollectionBook Empty => new(0, "", [], "", "");
}

public interface ICollectionStore
{
    Task<CollectionBook> ReadCollectionsAsync(CatalogStamp scope, CancellationToken ct);
    Task SaveCollectionsAsync(CatalogStamp scope, long expectedVersion, CollectionBook next, CancellationToken ct);
}

public interface ICollectionRules
{
    void Validate(CollectionBook book, string libraryId);
    CollectionBook Save(CollectionBook current, string libraryId, CollectionEntry definition,
        string operation, string digest);
    CollectionBook Remove(CollectionBook current, string libraryId, string id, string operation, string digest);
}
