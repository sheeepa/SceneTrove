using SceneTrove.Kernel;

namespace SceneTrove.Modules.Delivery.Contracts;

// Keys are logical destinations. Only a receiving application can turn them into real host objects.
public sealed record ProjectTarget(string Project,string Session,string Host,string Version,string Name,
    string Destination,string Preset,string[] Mounts,string[] Plugins,string[] Formats,bool Compatible,
    bool Simulated,long Generation);
public sealed record DeliverySource(AssetReference Item,string Name,string SourceKey,string Format,string Purpose,
    string Digest,long Bytes,string Permission,string? Package,string? Engine,string[] Needs,string[] Blockers,
    string[] Warnings,int? Slots,int?[] Dimensions);
public sealed record ProjectObject(string Mapping,string Project,string Purpose,string Digest,string Dependencies,
    string Permission,string Owner,string State,bool Modified,bool Referenced);
public sealed record DeliveryPart(DeliverySource Source,string Mapping,string DependencyDigest,string Action,
    string[] Blockers,string[] Warnings);
public sealed record DeliveryReview(ProjectTarget Target,DeliveryPart[] Parts,int Created,int Reused,
    int Blocked,string[] Warnings,long NewBytes);

public interface IProjectDecisions
{
    DeliveryReview Review(ProjectTarget target,DeliverySource[] files,ProjectObject[] existing,CancellationToken ct);
}
