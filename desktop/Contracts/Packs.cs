namespace Shijing.Contracts;
public sealed record Pack(string SourceId,int Meshes,int Blueprints,int Images,string Revision,bool Pinned);
public sealed record PackList(string ScopeEpoch,string CatalogRev,Pack[] Items);
public sealed record Cover(string Origin,bool Stale,byte[] Pixels);
public interface IPacks
{
    Task<PackList> PacksAsync(CancellationToken ct);
    Task<Cover> CoverAsync(PackList snapshot,Pack item,CancellationToken ct);
    Task PinAsync(Pack item,Asset? asset,string operation,CancellationToken ct);
}
