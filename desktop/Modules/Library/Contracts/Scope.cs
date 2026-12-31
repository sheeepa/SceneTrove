using SceneTrove.Kernel;
namespace SceneTrove.Modules.Library.Contracts;

public interface ILibraryVersion
{
    Task<CatalogStamp> VersionAsync(CancellationToken ct);
}

public interface IReadScope
{
    bool Restricted { get; }
    IReadOnlySet<PackKey> Allowed { get; }
    void Check(CatalogStamp current, bool preview = false);
}
