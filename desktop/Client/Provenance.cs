using Shijing.Contracts;
namespace Shijing.Client;

public sealed partial class CoreHost : IProvenance,ILibraryReports
{
    public Task<RightsSheet> RightsAsync(string asset,CancellationToken ct)=>Client.RightsAsync(asset,ct);
    public Task<Registered> RecordAsync(RightsSheet current,bool pack,SourceCredits? record,string operation,CancellationToken ct)=>
        Client.RecordAsync(current,pack,record,operation,ct);
    public Task<UsageManifest> ManifestAsync(string scene,string revision,CancellationToken ct)=>Client.ManifestAsync(scene,revision,ct);
    public string SaveManifest(string redactedText)=>SaveLibraryReport("UsageReports",redactedText);
}
public sealed partial class CoreClient : IProvenance
{
    public Task<RightsSheet> RightsAsync(string asset,CancellationToken ct)=>
        Send<RightsSheet>("library/rights/"+Uri.EscapeDataString(asset),ct);
    public Task<Registered> RecordAsync(RightsSheet current,bool pack,SourceCredits? record,string operation,CancellationToken ct)=>
        Send<Registered>("library/rights/"+Uri.EscapeDataString(current.AssetId),ct,
            _=>new{current.Revision,expected=current.Stamp,pack,record=record==null?null:
                new{record.Creator,record.Site,record.Received,record.License,record.Proof,record.Reviewer,record.Uses}},operation);
    public Task<UsageManifest> ManifestAsync(string scene,string revision,CancellationToken ct)=>
        Send<UsageManifest>($"library/manifest/{Uri.EscapeDataString(scene)}/{Uri.EscapeDataString(revision)}",ct);
}
