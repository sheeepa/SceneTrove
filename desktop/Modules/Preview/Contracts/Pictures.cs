using Shijing.Modules.Catalog.Contracts;
namespace Shijing.Modules.Preview.Contracts;

public interface IThumbnailSource
{
    Task<byte[]> ThumbnailAsync(CatalogItem item, CancellationToken ct);
}

public interface IPreviewPolicy
{
    string? Check(byte[] bytes, bool remote);
}
