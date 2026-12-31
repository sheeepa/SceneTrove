using SceneTrove.Kernel;
namespace SceneTrove.ApplicationContracts;

public enum PreviewSize { Gallery, Remote }
public sealed record PreviewResult(byte[] Png, string? Problem = null);
public interface IPreviewQuery
{
    Task<PreviewResult> ReadAsync(AssetReference asset, PreviewSize size, CancellationToken ct);
}

public interface IPreviewEncoder
{
    byte[] Encode(byte[] png, int maxEdge, int maxBytes);
}
