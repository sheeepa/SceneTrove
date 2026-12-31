using Avalonia;

namespace SceneTrove.Studio;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args is not ([] or ["--self-check"] or ["--portable"])) return 2;
        return AppBuilder.Configure<StudioApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}
