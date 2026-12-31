using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace SceneTrove.Adapters.Models;

internal static class ModelJob
{
    [StructLayout(LayoutKind.Sequential)]
    struct Memory
    {
        public uint Size, Load;
        public ulong Total, Available, Page, PageFree, Virtual, VirtualFree, Extended;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GlobalMemoryStatusEx(ref Memory memory);
    public static WorkerSupervisor Supervise(Process process) =>
        WorkerSupervisor.Attach(process,10L<<30,2);

    public static void MemoryCheck()
    {
        var state = new Memory { Size = (uint)Marshal.SizeOf<Memory>() };
        if (!GlobalMemoryStatusEx(ref state) || state.Available < 6UL << 30) throw new ReadFailure("busy");
    }

    internal sealed record Desktop(int Id,long Started);

    // Never inspect an editor's command line, project, window, files or scene.
    static Desktop? Active()
    {
        var processes=Process.GetProcesses();
        Desktop? editor=null;
        try
        {
            foreach(var process in processes)
            {
                string name;
                try {name=process.ProcessName;}
                catch(InvalidOperationException){continue;}
                if(name.Equals("UnrealEditor",StringComparison.OrdinalIgnoreCase))
                {
                    if(editor!=null)throw new ReadFailure("busy");
                    editor=new(process.Id,process.StartTime.ToFileTimeUtc());
                }
                else if(name.StartsWith("UnrealEditor",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("UE4Editor",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("ShaderCompileWorker",StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("UnrealBuildTool",StringComparison.OrdinalIgnoreCase))throw new ReadFailure("busy");
            }
            return editor;
        }
        catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            throw new ReadFailure("busy");
        }
        finally {foreach(var process in processes)process.Dispose();}
    }

    static void RequireHeadroom()
    {
        var memory=new Memory{Size=(uint)Marshal.SizeOf<Memory>()};
        if(!GlobalMemoryStatusEx(ref memory) || memory.Available<(12UL<<30) || memory.PageFree<(16UL<<30))
            throw new ReadFailure("busy");
    }

    internal static Desktop Review()
    {
        RequireHeadroom();
        return Active()??throw new ReadFailure("busy");
    }

    public static void CheckEditor(Desktop? approved=null,bool start=false)
    {
        var desktop=Active();
        if(desktop==null)return;
        if(approved!=desktop)throw new ReadFailure("busy");
        if(start)RequireHeadroom();
        else MemoryCheck();
    }
}
