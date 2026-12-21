using Shijing.Contracts;
namespace Shijing.Client;

public sealed partial class CoreHost : IInspection
{
    public Task<ProjectReview> InspectAsync(string sceneId,string revision,string descriptor,CancellationToken ct)=>
        Client.InspectAsync(sceneId,revision,descriptor,ct);
}
public sealed partial class CoreClient : IInspection
{
    public Task<ProjectReview> InspectAsync(string sceneId,string revision,string descriptor,CancellationToken ct)=>
        Send<ProjectReview>("projects/inspect",ct,_=>new{sceneId,revision,descriptor});
}
