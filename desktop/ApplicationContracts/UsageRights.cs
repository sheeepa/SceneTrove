using Shijing.Kernel;
namespace Shijing.ApplicationContracts;

public sealed record UsageRights(AssetReference Asset,string Source,string Author,string License,string Evidence,
    string Usage,string Processing,string Redistribution);

public interface IAssetRights
{
    Task<UsageRights?> ReadAsync(AssetReference asset,CancellationToken ct);
    Task SaveAsync(UsageRights next,UsageRights? previous,string operation,CancellationToken ct);
}
