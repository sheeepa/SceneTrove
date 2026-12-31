namespace SceneTrove.Contracts;
public sealed record LibraryStamp(string CatalogRev,string ScopeEpoch,string Revision);
public sealed record SourceCredits(string Creator,string Site,string Received,string License,string Proof,string Reviewer,string Uses,string Reviewed="");
public sealed record RightsSheet(string AssetId,string Revision,string PackId,int Members,LibraryStamp Stamp,
    SourceCredits? Pack,SourceCredits? File,bool Outdated,bool Conflict);
public sealed record Registered(string Revision);
public sealed record ManifestLine(bool Chosen,bool Visible,bool Changed,bool Conflict,bool File,bool Known,string Uses);
public sealed record UsageManifest(LibraryStamp Stamp,ManifestLine[] Lines);
public interface IProvenance
{
    Task<RightsSheet> RightsAsync(string asset,CancellationToken ct);
    Task<Registered> RecordAsync(RightsSheet current,bool pack,SourceCredits? record,string operation,CancellationToken ct);
    Task<UsageManifest> ManifestAsync(string scene,string revision,CancellationToken ct);
}
public interface ILibraryReports
{
    string SaveManifest(string redactedText);
}
