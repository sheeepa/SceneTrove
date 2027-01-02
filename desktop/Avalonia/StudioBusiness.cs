using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using SceneTrove.ApplicationContracts;
using SceneTrove.Host;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using SkiaSharp;
using static SceneTrove.ApplicationContracts.StudioOutput;

namespace SceneTrove.Studio;

// UI effects and adapter wiring only. Pure use cases run without a window dispatcher.
internal sealed class StudioBusiness(Window owner,StudioShell shell)
{
    static byte[] Encode(RenderedView frame)
    {
        using var pixels=new SKBitmap(320,320,SKColorType.Bgra8888,SKAlphaType.Opaque);
        Marshal.Copy(frame.Bgra,0,pixels.GetPixels(),frame.Bgra.Length);
        using var png=pixels.Encode(SKEncodedImageFormat.Png,100);
        return png.ToArray();
    }

    public StudioAccess Bind(StudioGrant grants)
    {
        var window=owner as StudioWindow;
        StudioWindow Required()=>window??throw Denied();
        var session=new SessionActions(shell,new WindowEffects(
            ct=>window?.Layout is {} layout && Path.GetFileName(layout.Program)=="App"
                ?layout.CheckPayloadAsync(ct):throw Denied(),
            ()=>(window?.Pictures.LimitBytes,window?.Pictures.CacheBytes),
            size=>Required().Pictures.Limit(size),()=>Required().Pictures.Trim(true),
            enabled=>shell.English==enabled?Task.CompletedTask:Required().ExecuteAsync("language")));
        async Task Cover(CancellationToken ct)=>await Dispatcher.UIThread.InvokeAsync(
            ()=>shell.RefreshCoverAsync(()=>window?.Pictures.Clear()));
        async Task<ReadReply> OnSession(StudioRequest work,CancellationToken ct)=>
            await Dispatcher.UIThread.InvokeAsync(()=>session.RunAsync(work,ct));
        return ReadServices.BindStudio(grants,new StudioServices(shell.LibraryId,shell.Organization,shell.Rights,
            shell.Sheets,shell.Models,shell.Jobs,shell.Viewer,shell.Textures,shell.Relations,shell.Projects,shell.Transfer,
            shell.Desk.HasFullScopeAsync,Encode,Cover,OnSession,
            window==null?null:async (focus,ct)=>await Dispatcher.UIThread.InvokeAsync(()=>window.RevealAsync(focus,ct))));
    }
}
