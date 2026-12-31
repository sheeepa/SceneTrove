namespace SceneTrove.Contracts;

public sealed record Estimate(string SceneId,string Revision,string TargetId,string[] Approved,
    string Status,string Message,string[] Facts);
public sealed record WorkItem(string AssetId,string State,string Error,int Attempts);
public sealed record WorkList(int Total,int Failed,WorkItem[] Jobs);
public interface IReview
{
    Task<Estimate> ReviewAsync(string sceneId,string revision,CancellationToken ct);
    Task<WorkList> JobsAsync(CancellationToken ct);
}
