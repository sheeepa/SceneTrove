using SceneTrove.Kernel;
using SceneTrove.Modules.Models.Contracts;

namespace SceneTrove.Adapters.Models;

public sealed partial class LocalModelKit : IForegroundAccess
{
    volatile ModelJob.Desktop? foreground;
    public bool EditorAllowed=>foreground!=null;
    public Action ReviewEditor(bool allow)
    {
        if(!managedLibrary)throw new ReadFailure("not_available");
        CheckWindows();
        CheckHome();
        var prior=foreground;
        var candidate=allow?ModelJob.Review():null;
        return ()=>
        {
            if(!execution.Wait(0))throw new ReadFailure("busy");
            try
            {
                ObjectDisposedException.ThrowIf(disposed,this);
                if(foreground!=prior || allow && ModelJob.Review()!=candidate)
                    throw new ReadFailure("stale_snapshot");
                // Revoke existing workers even on enable. A newly authorized query has a
                // single CPU thread budget and must not inherit a former worker.
                ResetWorkers();
                foreground=candidate;
            }
            finally {execution.Release();}
        };
    }
}
