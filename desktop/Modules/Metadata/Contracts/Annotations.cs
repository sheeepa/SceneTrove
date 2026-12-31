using SceneTrove.Kernel;

namespace SceneTrove.Modules.Metadata.Contracts;

public sealed record Annotation(AssetReference Asset, string Note, string Form);
public sealed record Annotations(long Version, Annotation[] Notes);
public sealed record Rights(AssetReference Asset, string Source, string Author, string License, string Evidence,
    string Usage, string Processing, string Redistribution);
public interface IRightsStore
{
    Rights? For(AssetReference reference);
    void SaveRights(CatalogStamp stamp, Rights value, Rights? expected, string operation);
}
