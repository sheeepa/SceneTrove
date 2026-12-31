using SceneTrove.Modules.Catalog.Contracts;
namespace SceneTrove.Modules.Preview.Contracts;

public interface IThumbnailSource
{
    Task<byte[]> ThumbnailAsync(CatalogItem item, CancellationToken ct);
}

public interface IPreviewPolicy
{
    string? Check(byte[] bytes, bool remote);
}
