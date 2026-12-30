using Shijing.Modules.Catalog.Contracts;

namespace Shijing.Modules.Relations.Contracts;

public sealed record CatalogRelation(StoredAsset Item, FormatObservation? Observation, bool Current, bool CanCopy);
