using Shijing.Adapters.Storage;
using Shijing.ApplicationContracts;
using Shijing.Kernel;
using Shijing.Modules.Metadata.Contracts;

namespace Shijing.StudioHost;

internal sealed class UsageService(LibraryScope scope,DocumentStore documents,SelectionStore selection)
    : IAssetRights,IOrganizationExtras
{
    public Task<UsageRights?> ReadAsync(AssetReference asset,CancellationToken ct)
    {
        var view=scope.Current(ct);
        var r=documents.For(asset);
        scope.Verify(view.Stamp,ct);
        return Task.FromResult(r==null ? null : new UsageRights(asset,r.Source,r.Author,r.License,r.Evidence,
            r.Usage,r.Processing,r.Redistribution));
    }

    public Task SaveAsync(UsageRights next,UsageRights? previous,string operation,CancellationToken ct)
    {
        static Rights Convert(UsageRights item) => new(item.Asset,item.Source,item.Author,item.License,
            item.Evidence,item.Usage,item.Processing,item.Redistribution);
        documents.SaveRights(scope.Current(ct).Stamp,Convert(next),previous==null?null:Convert(previous),operation);
        return Task.CompletedTask;
    }

    public async Task<OrganizationExtras> ReadExtrasAsync(AssetReference asset,CancellationToken ct)
    {
        var rights=await ReadAsync(asset,ct);
        bool? verified=rights?.Usage switch { "yes"=>true, "no"=>false, _=>null };
        return new(selection.Get().Favorites.Contains(asset),verified);
    }
}
