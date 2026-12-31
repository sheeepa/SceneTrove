using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Models.Contracts;

namespace SceneTrove.UseCases;

public sealed partial class ModelCenter : IInteractiveCpu
{
    public bool EditorAllowed=>models is IForegroundAccess {EditorAllowed:true};

    public Task<EditorReview> ReviewEditorAsync(bool enabled,CancellationToken ct)=>Run(async token=>
    {
        if(models is not IForegroundAccess permission)throw new ReadFailure("not_available");
        var stamp=await SessionAsync(token);
        var confirm=permission.ReviewEditor(enabled);
        long expiry=Environment.TickCount64+120000;
        int consumed=0;
        async Task Apply(CancellationToken request)
        {
            if(Interlocked.Exchange(ref consumed,1)!=0 || Environment.TickCount64>=expiry)
                throw new ReadFailure("stale_snapshot");
            await Run(async gate=>
            {
                await Recheck(stamp,gate);
                lock(lifecycle)
                {
                    gate.ThrowIfCancellationRequested();
                    if(closing || calls!=1 || Environment.TickCount64>=expiry)throw new ReadFailure("busy");
                    confirm();
                }
                return true;
            },request,write:true);
        }
        return new EditorReview(enabled,Apply);
    },ct);
}
