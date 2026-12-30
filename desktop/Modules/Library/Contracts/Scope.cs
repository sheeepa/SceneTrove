using Shijing.Kernel;
namespace Shijing.Modules.Library.Contracts;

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
