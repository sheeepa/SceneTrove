namespace SceneTrove.Contracts;

public sealed record Session(string RequestId, int Major, int Minor, string InstanceId,
    string ProfileId, string[] Capabilities, string EventSeq, string ScopeEpoch, string Build);

public interface ISession
{
    Task<Session> ConnectAsync(CancellationToken cancellation);
}
