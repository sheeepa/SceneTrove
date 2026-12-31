using SceneTrove.Kernel;
using SceneTrove.Modules.Selection.Contracts;
using static SceneTrove.Modules.Selection.Domain.CollectionIdentity;

namespace SceneTrove.Modules.Selection.Application;

public sealed class CollectionRules : ICollectionRules
{
    public void Validate(CollectionBook book, string libraryId)
    {
        Require(Valid(libraryId));
        if (book is null || book.Version < 0 || book.Version == long.MaxValue || book.Rows is not { Length: <= 256 })
            throw new ReadFailure("invalid_collection");
        if (book.Version == 0)
        {
            Require(book.LibraryId == "" && book.Rows.Length == 0 && book.LastOperation == "" &&
                book.LastDigest == "", "invalid_collection");
            return;
        }
        Require(book.LibraryId == libraryId, "not_available");
        Require(Valid(book.LastOperation) && book.LastDigest is { Length: 64 } &&
            book.LastDigest.All(char.IsAsciiHexDigit));
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in book.Rows)
        {
            if (entry == null || !Valid(entry.Id) || !ids.Add(entry.Id) || entry.Name != Name(entry.Name) ||
                entry.Filter is not { Length: >= 1 and <= 32768 }) throw new ReadFailure("invalid_collection");
            Require(names.Add(entry.Name), "collection_conflict");
            if (entry.PackIds is { } packs)
                Require(packs.Length is >= 1 and <= 128 && packs.All(Valid) && packs.Distinct().Count() == packs.Length);
        }
    }

    public CollectionBook Save(CollectionBook current, string libraryId, CollectionEntry definition,
        string operation, string digest)
    {
        Validate(current, libraryId);
        var next = definition with { Name = Name(definition.Name), PackIds = definition.PackIds?.ToArray() };
        var rows = current.Rows.ToList();
        int index = rows.FindIndex(c => c.Id == next.Id);
        if (index == -1) rows.Add(next);
        else rows[index] = next;
        var result = new CollectionBook(checked(current.Version + 1), libraryId, rows.ToArray(), operation, digest);
        Validate(result, libraryId);
        return result;
    }

    public CollectionBook Remove(CollectionBook current, string libraryId, string id, string operation, string digest)
    {
        Validate(current, libraryId);
        var rows = current.Rows.Where(c => c.Id != id).ToArray();
        Require(current.Rows.Length == rows.Length + 1, "not_available");
        var result = new CollectionBook(checked(current.Version + 1), libraryId, rows, operation, digest);
        Validate(result, libraryId);
        return result;
    }
}
