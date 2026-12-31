using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Modules.Relations.Contracts;

public sealed record CatalogRelation(StoredAsset Item, FormatObservation? Observation, bool Current, bool CanCopy);
