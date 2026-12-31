namespace SceneTrove.Contracts;
public sealed record TestRule(string Field,uint Low,uint High,bool Required);
public sealed record CheckPackage(string Id,string Publisher,uint Version,int Major,int Minor,
    string[] Capabilities,TestRule[] Rules,string Digest);
public sealed record CheckPreview(CheckPackage Info);
public sealed record CheckEntry(string Id,uint Version,bool Enabled,string Generation,int Failures,CheckPackage? Info)
{
    public bool Default {get;init;}
}
public sealed record PresetThreshold(string Field,string Unit,uint Min,uint Max,bool Required);
public sealed record PresetFile(int Format,string Id,string Publisher,uint Version,PresetThreshold[] Rules)
{
    public static string Unit(string field)=>field switch
    {
        "widthMm" or "depthMm" or "heightMm"=>"mm",
        "widthPx" or "heightPx"=>"px",
        "slots" or "triangles"=>"count",
        _=>throw new ArgumentException(nameof(field))
    };
    public static PresetFile From(CheckPackage package)=>new(1,package.Id,package.Publisher,package.Version,
        package.Rules.Select(r=>new PresetThreshold(r.Field,Unit(r.Field),r.Low,r.High,r.Required)).ToArray());
}
public sealed record ExtensionSet(CheckEntry[] Items);
public sealed record CheckReading(string Field,uint? Value,uint Low,uint High,string Status);
public sealed record CheckedAsset(string Operation,string Id,string Generation,string AssetId,string Revision,CheckReading[] Notes);
public interface IExtensions
{
    string ReadDeclaration(string file);
    Task<ExtensionSet> ValidatorsAsync(CancellationToken ct);
    Task<CheckPreview> PreviewExtensionAsync(string document,CancellationToken ct);
    Task<Registered> SetExtensionAsync(string id,string expected,string action,string? document,string op,CancellationToken ct);
    Task<CheckedAsset> ValidateAsync(CheckEntry entry,Asset item,string op,CancellationToken ct);
    Task StopValidationAsync(string operation,CancellationToken ct);
}
