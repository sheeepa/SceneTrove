using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.Modules.Metadata.Domain.MetadataValues;

namespace SceneTrove.Modules.Metadata.Application;

internal static class MetadataEdits
{
    internal static TypedField Normalize(TypedField field)
    {
        string name = Required(field.Name, 64);
        Size(field.Choices, 64);
        switch (field.Kind)
        {
            case "Text":
                Require(field.Number == null && field.Unit == null && field.Choices.Length == 0);
                return field with { Name = name, Text = Required(field.Text, 1024) };
            case "Choice":
                Require(field.Number == null && field.Unit == null && field.Choices.Length > 0);
                var options = field.Choices.Select(c => Required(c, 80)).ToArray();
                Unique(options);
                var selected = Required(field.Text, 80);
                return field with
                {
                    Name = name, Choices = options,
                    Text = options.SingleOrDefault(value => Names.Equals(value, selected))
                        ?? throw new ReadFailure("invalid_input")
                };
            case "Number":
                Require(field.Text == null && field.Choices.Length == 0 && ValidNumber(field.Number));
                return field with { Name = name, Unit = Text(field.Unit, 24) };
            default:
                throw new ReadFailure("invalid_input");
        }
    }

    static string? Change(string? patch, string? previous, int limit, bool multiline = false) =>
        patch == null ? previous : Text(patch, limit, multiline);

    internal static MetadataEntry Edit(MetadataEntry current, MetadataEdit edit)
    {
        Size(edit.AddTags, 64);
        Size(edit.RemoveTags, 64);
        Size(edit.Aliases, 64);
        Size(edit.RemoveAliases, 64);
        Size(edit.Fields, 64);
        Size(edit.RemoveFields, 64);
        Require(edit.Rating is null or >= 0 and <= 5);
        var add = edit.AddTags.Select(Tag).ToArray();
        var remove = edit.RemoveTags.Select(Tag).ToHashSet(Names);
        Require(!add.Any(remove.Contains));
        var tags = current.Tags.Where(t => !remove.Contains(t)).Concat(add).Distinct(Names).ToArray();

        var removeAliases = edit.RemoveAliases.Select(Tag).ToHashSet(Names);
        var aliases = current.Aliases.Where(a => !remove.Contains(a.Tag) && !removeAliases.Contains(a.Alias))
            .ToDictionary(a => a.Alias, Names);
        foreach (var link in edit.Aliases)
        {
            var alias = Tag(link.Alias);
            var target = Tag(link.Tag);
            string tag = tags.SingleOrDefault(t => Names.Equals(t, target)) ?? throw new ReadFailure("invalid_input");
            Require(!removeAliases.Contains(alias) && (!aliases.TryGetValue(alias, out var old) ||
                Names.Equals(old.Tag, tag)), "alias_conflict");
            aliases[alias] = new(tag, alias);
        }
        // The dictionary is local to this asset. Removing an alias never removes a sibling's decision.
        var removedFields = edit.RemoveFields.Select(name => Required(name, 64)).ToHashSet(Names);
        var fields = current.Fields.Where(f => !removedFields.Contains(f.Name)).ToDictionary(f => f.Name, Names);
        var updates = edit.Fields.Select(Normalize).ToArray();
        Unique(updates.Select(f => f.Name));
        foreach (var field in updates)
        {
            Require(!removedFields.Contains(field.Name));
            fields[field.Name] = field;
        }

        var manual = current.Manual.ToList();
        if (edit.Title != null) manual.Add("title");
        if (edit.Category != null) manual.Add("category");
        if (edit.Description != null) manual.Add("description");
        return current with
        {
            Tags = tags, Aliases = aliases.Values.ToArray(), Fields = fields.Values.ToArray(),
            Color = edit.Color == null ? current.Color : Color(edit.Color),
            Rating = edit.Rating switch { null => current.Rating, 0 => null, _ => edit.Rating },
            Note = Change(edit.Note, current.Note, 4096, true),
            Title = Change(edit.Title, current.Title, 160),
            Category = Change(edit.Category, current.Category, 128),
            Description = Change(edit.Description, current.Description, 4096, true),
            Manual = manual.Distinct().ToArray()
        };
    }
}
