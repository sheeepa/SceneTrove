using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.Modules.Metadata.Domain.MetadataValues;

namespace SceneTrove.Modules.Metadata.Application;

public sealed class MetadataRules : IMetadataRules
{
    public MetadataEntry Edit(MetadataEntry current, MetadataEdit edit) => MetadataEdits.Edit(current, edit);
    public MetadataEntry Suggest(MetadataEntry current, Proposal suggestion) => SuggestionRules.Suggest(current, suggestion);
    public MetadataEntry Decide(MetadataEntry current, string proposalId, bool accept) =>
        SuggestionRules.Decide(current, proposalId, accept);

    static void ValidateEntry(MetadataEntry item, string libraryId)
    {
        ValidReference(item.Asset, libraryId);
        Require(item.Rating is null or >= 1 and <= 5);
        Require(Color(item.Color) == item.Color && Text(item.Note, 4096, true) == item.Note &&
            Text(item.Title, 160) == item.Title && Text(item.Category, 128) == item.Category &&
            Text(item.Description, 4096, true) == item.Description);
        Size(item.Tags, 64);
        Size(item.Aliases, 64);
        Size(item.Fields, 64);
        Size(item.Suggestions, 64);
        Size(item.Manual, 3);
        Require(item.Manual.All(m => m is "title" or "category" or "description"));
        Unique(item.Manual);
        Unique(item.Tags);
        Unique(item.Aliases.Select(x => x.Alias), "alias_conflict");
        Unique(item.Fields.Select(x => x.Name));
        Require(item.Tags.All(t => t == Tag(t)));
        Require(item.Aliases.All(a => a.Alias == Tag(a.Alias) && item.Tags.Contains(a.Tag)));
        foreach (var field in item.Fields)
        {
            var normalized = MetadataEdits.Normalize(field);
            Require(field == normalized with { Choices = field.Choices } &&
                field.Choices.SequenceEqual(normalized.Choices));
        }
        foreach (var suggestion in item.Suggestions)
        {
            var normalized = SuggestionRules.Normalize(suggestion);
            Require(suggestion == normalized with { Tags = suggestion.Tags } &&
                suggestion.Tags.SequenceEqual(normalized.Tags));
        }
        Require(item.Suggestions.Select(p => p.Id).Distinct().Count() == item.Suggestions.Length);
    }

    static void ValidateVocabulary(MetadataEntry[] rows)
    {
        // A short alias may only mean one canonical path, including across a batch.
        var canonical = new HashSet<string>(Names);
        var aliases = new Dictionary<string, string>(Names);
        foreach (var row in rows)
        {
            foreach (var tag in row.Tags)
            {
                canonical.Add(tag);
                for (int i = tag.IndexOf('/'); i >= 0; i = tag.IndexOf('/', i + 1))
                    canonical.Add(tag[..i]);
            }
            foreach (var alias in row.Aliases)
            {
                Require(!aliases.TryGetValue(alias.Alias, out var existing) ||
                    Names.Equals(alias.Tag, existing), "alias_conflict");
                aliases[alias.Alias] = alias.Tag;
            }
        }
        Require(!canonical.Overlaps(aliases.Keys), "alias_conflict");
    }

    public void Validate(MetadataBook book, string libraryId)
    {
        Key(libraryId);
        if (book is null || book.Version < 0 || book.Version == long.MaxValue)
            throw new ReadFailure("invalid_metadata");
        Size(book.Rows, 65536);
        Size(book.Undo, 128);
        if (book.Version == 0)
        {
            Require(book.LibraryId == "" && book.Rows.Length == 0 && book.Undo.Length == 0 &&
                book.LastOperation == "" && book.LastDigest == "", "invalid_metadata");
            return;
        }
        Require(book.LibraryId == libraryId, "not_available");
        Key(book.LastOperation);
        Require(book.LastDigest is { Length: 64 } && book.LastDigest.All(char.IsAsciiHexDigit));
        foreach (var row in book.Rows.Concat(book.Undo)) ValidateEntry(row, libraryId);
        Require(book.Rows.Select(r => r.Asset).Distinct().Count() == book.Rows.Length);
        Require(book.Undo.Select(r => r.Asset).Distinct().Count() == book.Undo.Length);
        ValidateVocabulary(book.Rows);
    }

    public MetadataBook Next(MetadataBook current, string libraryId, MetadataEntry[] changes, string operation,
        string digest, bool undo)
    {
        Validate(current, libraryId);
        if (undo && current.Undo.Length == 0) throw new ReadFailure("nothing_to_undo");
        if (undo) changes = current.Undo;
        Size(changes, 128);
        Require(changes.Length > 0 && changes.DistinctBy(c => c.Asset).Count() == changes.Length);
        var map = current.Rows.ToDictionary(r => r.Asset);
        var previous = new List<MetadataEntry>(changes.Length);
        foreach (var row in changes)
        {
            ValidReference(row.Asset, libraryId);
            if (!undo) previous.Add(map.GetValueOrDefault(row.Asset) ?? MetadataEntry.Blank(row.Asset));
            if (row is { Tags.Length: 0, Aliases.Length: 0, Fields.Length: 0, Manual.Length: 0,
                         Suggestions.Length: 0, Color: null, Rating: null, Note: null, Title: null,
                         Category: null, Description: null })
                map.Remove(row.Asset);
            else
                map[row.Asset] = row;
        }
        var next = new MetadataBook(checked(current.Version + 1), libraryId, map.Values.ToArray(),
            previous.ToArray(), operation, digest);
        Validate(next, libraryId);
        return next;
    }
}
