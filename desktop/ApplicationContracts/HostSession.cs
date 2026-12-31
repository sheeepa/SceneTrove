using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

// Only the desktop can choose a local exchange directory. No client supplies a host path or session.
public sealed record HostSession(int Protocol,string Host,string Version,string Session,string Project,string Name,string Preset);
public sealed record ConnectedHost(string Ticket,HostSession Endpoint,bool Preferred);
public interface IHostSessions
{
    Task<ConnectedHost[]> DiscoverAsync(string directory,CancellationToken ct);
    Task<HostOffer> PrepareSendAsync(AssetReference[] selected,string connection,string? client,CancellationToken ct,bool wholeGroup=false);
    void Forget(string connection);
}
