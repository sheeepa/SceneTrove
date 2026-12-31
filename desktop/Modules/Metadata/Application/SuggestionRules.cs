using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.Modules.Metadata.Domain.MetadataValues;

namespace SceneTrove.Modules.Metadata.Application;

internal static class SuggestionRules
{
    internal static Proposal Normalize(Proposal value)
    {
        Key(value.Id);
        Require(value.State is "Pending" or "Accepted" or "Rejected");
        Size(value.Tags, 64);
        var clean = value with
        {
            Model = Required(value.Model, 160),
            Tags = value.Tags.Select(Tag).Distinct(Names).ToArray(),
            Title = Text(value.Title, 160),
            Category = Text(value.Category, 128),
            Description = Text(value.Description, 4096, true)
        };
        Require(clean.Tags.Length > 0 || clean.Title != null || clean.Category != null || clean.Description != null);
        return clean;
    }

    static bool Same(Proposal left, Proposal right) =>
        (left.Model, left.Title, left.Category, left.Description) ==
        (right.Model, right.Title, right.Category, right.Description)
        && left.Tags.ToHashSet(Names).SetEquals(right.Tags);

    internal static MetadataEntry Suggest(MetadataEntry current, Proposal candidate)
    {
        Require(candidate.State == "Pending");
        var next = Normalize(candidate);
        var prior = current.Suggestions.SingleOrDefault(s => s.Id == next.Id);
        if (prior != null && !Same(prior, next)) throw new ReadFailure("operation_mismatch");
        // Re-analysis must not resurrect a declined suggestion under a new operation id.
        if (current.Suggestions.Any(s => Same(s, next))) return current;
        Require(current.Suggestions.Length < 64, "limit_exceeded");
        return current with { Suggestions = [.. current.Suggestions, next] };
    }

    internal static MetadataEntry Decide(MetadataEntry current, string id, bool accept)
    {
        Key(id);
        var proposal = current.Suggestions.SingleOrDefault(p => p.Id == id && p.State == "Pending")
            ?? throw new ReadFailure("stale_snapshot");
        var updated = current with
        {
            Suggestions = current.Suggestions.Select(p =>
                p == proposal ? p with { State = accept ? "Accepted" : "Rejected" } : p).ToArray()
        };
        if (!accept) return updated;
        string? Preserve(string key, string? previous, string? requested) =>
            current.Manual.Contains(key) || previous != null ? previous : requested;
        return updated with
        {
            Title = Preserve("title", current.Title, proposal.Title),
            Category = Preserve("category", current.Category, proposal.Category),
            Description = Preserve("description", current.Description, proposal.Description),
            Tags = current.Tags.Concat(proposal.Tags).Distinct(Names).ToArray()
        };
    }
}
