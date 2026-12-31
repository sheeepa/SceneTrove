namespace SceneTrove.Kernel;

public readonly record struct AssetReference(string LibraryId, string AssetId, string Revision);
public readonly record struct PackKey(string SourceId, string PackId, string Generation);
public readonly record struct CatalogStamp(string LibraryId, string InstanceId, string ScopeEpoch, string CatalogRev);

public sealed class ReadFailure(string code) : Exception(code)
{
    public string Code { get; } = code;
}
