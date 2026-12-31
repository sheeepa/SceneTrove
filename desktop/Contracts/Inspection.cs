namespace SceneTrove.Contracts;

public sealed record ProjectPlugin(string Name,bool Enabled);
public sealed record PackagePart(string Extension,string Bytes,string Digest);
public sealed record PackageCheck(string Kind,string Argument);
public sealed record ProjectFailure(string Reason,string[] Chain);
public sealed record ProjectCost(int Files,string Bytes,string Shared,int Reused,int Validations);
public sealed record PackageFacts(string SourceId,string Key,string Package,string ClassName,string Mount,string Engine,
    string Comparison,string[] Warnings,string[] Hard,string[] Soft,PackagePart[] Source,PackagePart[] Target,string? AssetId=null,string[]? Chain=null,string[]? Roots=null,PackageCheck[]? Checks=null);
public sealed record ConvertItem(string AssetId,string Name,string Format);
public sealed record ProjectReview(string SceneId,string Revision,bool ReadOnly,string[] Approved,
    string Name,string Engine,string DescriptorHash,string ContentIdentity,ProjectPlugin[] Plugins,string[] Modules,
    string Status,string Message,string[] Notes,PackageFacts[] Ledger,string? ScopeEpoch=null,string? CatalogRev=null,
    string[]? Ambiguous=null,ProjectFailure? Failure=null,ProjectCost? Estimate=null,ConvertItem[]? Conversion=null);

public interface IInspectionReports
{
    bool ReportsAvailable {get;}
    string SavePreflight(string descriptor,string redactedText);
}
public interface IInspection
{
    Task<ProjectReview> InspectAsync(string sceneId,string revision,string descriptor,CancellationToken ct);
}
