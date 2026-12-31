using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.Modules.Library.Application;

// A grant is for exactly one instance, source epoch and set of pack generations.
// A local view reuses the application's own permissions instead of impersonating a peer.
public sealed class ReadScope(CatalogStamp? stamp, IReadOnlySet<PackKey> allowed,
    bool previews, CancellationToken revoked, DateTimeOffset expires, TimeProvider clock) : IReadScope
{
    public bool Restricted => stamp.HasValue;
    public IReadOnlySet<PackKey> Allowed => allowed;
    public void Check(CatalogStamp current, bool preview = false)
    {
        if (revoked.IsCancellationRequested || clock.GetUtcNow() >= expires ||
            preview && !previews || stamp is {} origin && (allowed.Count == 0 ||
            current.LibraryId != origin.LibraryId || current.InstanceId != origin.InstanceId ||
            current.ScopeEpoch != origin.ScopeEpoch)) throw new ReadFailure("not_available");
    }
}
