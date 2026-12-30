using Shijing.Modules.Catalog.Contracts;
using Shijing.Modules.Metadata.Contracts;

namespace Shijing.Modules.Search.Contracts;

public sealed record SearchCondition(string Test, string? Value, decimal? Number, string? Unit, string? Field,
    SearchCondition[] Children);
public sealed record EvidenceNeeds(bool Facts, bool Extras);
public sealed record EvidenceRow(CatalogItem Item, ItemFacts? Facts, MetadataEntry Metadata, bool? Favorite,
    bool? LicenseVerified);
public sealed record Assessment(string Decision, string[] Reasons);

public interface IConditionPolicy
{
    EvidenceNeeds Validate(SearchCondition filter);
    Assessment Evaluate(SearchCondition filter, EvidenceRow row);
}
