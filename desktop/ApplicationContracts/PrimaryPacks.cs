using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public sealed record CommonFields(string Product,string[] Tags,string? Description=null,string? Author=null,
    string? Vendor=null,string? Source=null,string? License=null,string? Evidence=null,
    string? Acquired=null,string? Notes=null);

public sealed record PrimaryEdit(string Change,AssetReference[] Items,CommonFields? Fields=null,
    AssetReference? Target=null,string? Tag=null);

public sealed record ProductMember(AssetReference Asset,string Name,string? Product,string[] Tags,
    string? Description,string[] Exclusions,bool DescriptionExcluded,bool Fixed);

public sealed record PrimaryView(long Version,ProductMember Member,CommonFields? Common,
    AssetReference[] Members,bool CanUndo);
public sealed record ProductOption(AssetReference Representative,string Name,int Count);
public sealed record PrimaryDiff(ProductMember Before,ProductMember After);
public sealed record PrimaryPreview(string Ticket,string Change,PrimaryDiff[] Differences,int Count,long Version,CommonFields? Before,CommonFields? After);
public sealed record PrimaryResult(string State,string Operation,long Version);

public interface IPrimaryPacks
{
    Task<ProductOption[]> ListAsync(CancellationToken ct);
    Task<PrimaryView> ReadAsync(AssetReference item,CancellationToken ct);
    Task<PrimaryPreview> PreviewAsync(PrimaryEdit edit,CancellationToken ct);
    Task<PrimaryResult> ApplyAsync(string ticket,CancellationToken ct);
}
