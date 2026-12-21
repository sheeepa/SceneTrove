using Shijing.Contracts;
namespace Shijing.Client;

public sealed partial class CoreHost : ISmart,IIndexControl
{
    public Task<SearchState> PauseIndexAsync(string expectedOperation,string operation,CancellationToken ct)=>
        Client.PauseIndexAsync(expectedOperation,operation,ct);
    public Task<CaptionReply> ReadCaptionAsync(string id,CancellationToken ct)=>Client.ReadCaptionAsync(id,ct);
    public Task<SearchState> ReadSearchAsync(CancellationToken ct)=>Client.ReadSearchAsync(ct);
    public Task<SearchState> ChangeSearchAsync(string command,int? config,string? source,string operation,CancellationToken ct)=>
        Client.ChangeSearchAsync(command,config,source,operation,ct);
}
public sealed partial class CoreClient : ISmart,IIndexControl
{
    public Task<SearchState> PauseIndexAsync(string expectedOperation,string operation,CancellationToken ct)=>
        Send<SearchState>("search",ct,_=>new {action="pause",expectedOperation},operation);
    public Task<CaptionReply> ReadCaptionAsync(string id,CancellationToken ct)=>Send<CaptionReply>($"assets/{Uri.EscapeDataString(id)}/caption",ct);
    public Task<SearchState> ReadSearchAsync(CancellationToken ct)=>Send<SearchState>("search",ct);
    public Task<SearchState> ChangeSearchAsync(string command,int? config,string? source,string operation,CancellationToken ct)=>
        Send<SearchState>("search",ct,_=>new{action=command,config,source},operation);
}
