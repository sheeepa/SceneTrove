using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class CoreHost : IReview
{
    public Task<Estimate> ReviewAsync(string sceneId,string revision,CancellationToken ct) =>
        Client.ReviewAsync(sceneId,revision,ct);
    public Task<WorkList> JobsAsync(CancellationToken ct) => Client.JobsAsync(ct);
}
public sealed partial class CoreClient : IReview
{
    public Task<Estimate> ReviewAsync(string sceneId,string revision,CancellationToken ct) =>
        Send<Estimate>("plans",ct,_=> new {sceneId,revision,targetId="NightStreet"});
    public Task<WorkList> JobsAsync(CancellationToken ct) => Send<WorkList>("jobs",ct);
}
