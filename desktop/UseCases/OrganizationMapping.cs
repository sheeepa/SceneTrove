using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Search.Contracts;
using SceneTrove.Modules.Selection.Contracts;

namespace SceneTrove.UseCases;

internal static class OrganizationMapping
{
    static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 24,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<ConditionOp>(allowIntegerValues: false) }
    };

    internal static string Digest<T>(string action, long expected, T payload)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { action, expected, payload }, Json);
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    internal static T[] Copy<T>(T[]? items, int maximum = 256, bool allowEmpty = false)
    {
        if (items == null || (!allowEmpty && items.Length == 0) || items.Length > maximum ||
            items.Any(item => item == null)) throw new ReadFailure("invalid_input");
        return [.. items];
    }

    internal static MetadataEdit Patch(MetadataPatch p)
    {
        if (p == null) throw new ReadFailure("invalid_input");
        return new(Copy(p.AddTags ?? [], 64, true), Copy(p.RemoveTags ?? [], 64, true),
            Copy(p.Aliases ?? [], 64, true).Select(a => new AliasEntry(a.Tag, a.Alias)).ToArray(),
            Copy(p.RemoveAliases ?? [], 64, true), p.Color, p.Rating, p.Note,
            Copy(p.Fields ?? [], 64, true).Select(f => new TypedField(f.Name, f.Kind.ToString(),
                f.Text, f.Number, f.Unit, Copy(f.Choices ?? [], 64, true))).ToArray(),
            Copy(p.RemoveFields ?? [], 64, true), p.Title, p.Category, p.Description);
    }

    internal static Proposal Pending(SuggestionInput input) =>
        new(input.Id, input.Model, input.Title, input.Category, input.Description, Copy(input.Tags ?? [], 64, true), "Pending");

    internal static AssetNotes Notes(MetadataEntry row) => new(row.Asset, [.. row.Tags],
        row.Aliases.Select(a => new TagAlias(a.Tag, a.Alias)).ToArray(), row.Color, row.Rating, row.Note,
        row.Fields.Select(f => new UserField(f.Name, Enum.Parse<UserFieldKind>(f.Kind), f.Text, f.Number, f.Unit,
            [.. f.Choices])).ToArray(), row.Title, row.Category, row.Description,
        row.Suggestions.Select(p => new AssetSuggestion(new(row.Asset, p.Id,
            p.Model, p.Title, p.Category, p.Description, [.. p.Tags]), Enum.Parse<SuggestionState>(p.State))).ToArray(), [.. row.Manual]);

    internal static SearchCondition Condition(AssetCondition filter)
    {
        int nodes = 0;
        SearchCondition Map(AssetCondition value, int depth)
        {
            if (value == null || depth > 8 || ++nodes > 128 || value.Children?.Length > 32)
                throw new ReadFailure("invalid_condition");
            try
            {
                return new(value.Op.ToString(), value.Value?.Normalize(), value.Number, value.Unit?.Normalize(),
                    value.Field?.Normalize(), (value.Children ?? []).Select(c => Map(c, depth + 1)).ToArray());
            }
            catch (ArgumentException) { throw new ReadFailure("invalid_condition"); }
        }
        return Map(filter, 1);
    }

    internal static CollectionEntry Encode(SmartCollection collection, IConditionPolicy policy)
    {
        if (collection == null) throw new ReadFailure("invalid_collection");
        policy.Validate(Condition(collection.Filter));
        return new(collection.Id, collection.Name, "v1:" + JsonSerializer.Serialize(collection.Filter, Json),
            collection.PackIds == null ? null : Copy(collection.PackIds, 128));
    }

    internal static SmartCollection Decode(CollectionEntry entry, IConditionPolicy policy)
    {
        if (!entry.Filter.StartsWith("v1:", StringComparison.Ordinal)) throw new ReadFailure("invalid_collection");
        AssetCondition? filter;
        try { filter = JsonSerializer.Deserialize<AssetCondition>(entry.Filter.AsSpan(3), Json); }
        catch (JsonException) { throw new ReadFailure("invalid_collection"); }
        if (filter == null || JsonSerializer.Serialize(filter, Json) != entry.Filter[3..])
            throw new ReadFailure("invalid_collection");
        policy.Validate(Condition(filter));
        return new(entry.Id, entry.Name, filter, entry.PackIds?.ToArray());
    }
}
