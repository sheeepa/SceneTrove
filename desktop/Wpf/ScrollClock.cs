using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Shijing.Wpf;

// A window-scoped timer during scrolling only. It never changes the machine's timer resolution.
internal sealed class ScrollClock(Dispatcher ui,Action draw) : IDisposable
{
    [DllImport("kernel32.dll",EntryPoint="CreateWaitableTimerExW",ExactSpelling=true)]
    static extern SafeWaitHandle CreateTimer(nint attributes,nint name,uint flags,uint access);
    [DllImport("kernel32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    static extern bool SetWaitableTimer(SafeWaitHandle handle,ref long due,int interval,nint callback,nint state,bool resume);
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern uint WaitForSingleObject(SafeWaitHandle handle,uint timeout);

    long until;
    int active,posted;
    volatile bool closed;
    public bool Active=>Volatile.Read(ref active)!=0;
    public void Moved()
    {
        if(closed)return;
        Volatile.Write(ref until,Environment.TickCount64+110);
        Schedule();
    }
    void Schedule()
    {
        if(Interlocked.CompareExchange(ref active,1,0)==0)_=Task.Run(Run);
    }
    void Run()
    {
        bool available=false;
        try
        {
            const uint HighResolution=2,TimerAccess=0x00100002;
            using var timer=CreateTimer(0,0,HighResolution,TimerAccess);
            if(timer.IsInvalid)return;
            available=true;
            while(!closed && Environment.TickCount64<Volatile.Read(ref until))
            {
                long due=-50000;
                if(!SetWaitableTimer(timer,ref due,0,0,0,false) || WaitForSingleObject(timer,100)!=0)
                { available=false;return; }
                if(closed || ui.HasShutdownStarted)return;
                if(Interlocked.CompareExchange(ref posted,1,0)==0)
                    ui.BeginInvoke(DispatcherPriority.Render,Paint);
            }
        }
        finally
        {
            Volatile.Write(ref active,0);
            if(available && !closed && !ui.HasShutdownStarted && Environment.TickCount64<Volatile.Read(ref until))Schedule();
        }
    }
    void Paint()
    {
        Volatile.Write(ref posted,0);
        if(!closed && Environment.TickCount64<Volatile.Read(ref until))draw();
    }
    public void Dispose()=>closed=true;
}
