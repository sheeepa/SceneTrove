using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SceneTrove.ApplicationContracts;

namespace SceneTrove.Adapters;

public sealed class LocalReaderPipe : IDisposable
{
    readonly CancellationTokenSource shutdown = new();
    readonly SemaphoreSlim clients = new(8, 8);
    readonly Func<Stream, CancellationToken, Task> serve;
    readonly Task listen;
    readonly HashSet<Task> active = [];
    readonly Lock sync = new();

    public LocalReaderPipe(Func<Stream, CancellationToken, Task> serve)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        this.serve = serve;
        var first = NewPipe(PipeOptions.FirstPipeInstance);
        listen = Task.Run(() => AcceptAsync(first));
    }

    public bool Alive => !listen.IsCompleted && !shutdown.IsCancellationRequested;

    static NamedPipeServerStream NewPipe(PipeOptions options) =>
        new(ReadWire.PipeName, PipeDirection.InOut, 10, PipeTransmissionMode.Byte,
            options | PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous, 16384, 65536);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);

    static bool IsReader(NamedPipeServerStream pipe)
    {
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint id) || id is 0 or > int.MaxValue) return false;
        using var process = Process.GetProcessById((int)id);
        var expected = Path.Combine(AppContext.BaseDirectory, "SceneTrove.Mcp.exe");
        return string.Equals(process.MainModule?.FileName, expected, StringComparison.OrdinalIgnoreCase) &&
            new FileInfo(expected).LinkTarget == null && !process.HasExited;
    }

    async Task AcceptAsync(NamedPipeServerStream first)
    {
        var next = first;
        try
        {
            while (!shutdown.IsCancellationRequested)
            {
                await clients.WaitAsync(shutdown.Token);
                await next.WaitForConnectionAsync(shutdown.Token);
                var connected = next;
                try { next = NewPipe(PipeOptions.None); }
                catch { connected.Dispose(); throw; }
                var task = HandleAsync(connected);
                lock (sync) active.Add(task);
                _ = task.ContinueWith(done =>
                {
                    lock (sync) active.Remove(done);
                    clients.Release();
                }, TaskScheduler.Default);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException
            or UnauthorizedAccessException) { }
        finally { next.Dispose(); shutdown.Cancel(); }
    }

    async Task HandleAsync(NamedPipeServerStream pipe)
    {
        using (pipe)
        {
            try { if (IsReader(pipe)) await serve(pipe, shutdown.Token); }
            catch (Exception) { /* A broken or malformed peer ends only its own connection. */ }
        }
    }

    public void Dispose() => shutdown.Cancel();

    public async Task DrainAsync()
    {
        await listen.ConfigureAwait(false);
        Task[] pending;
        lock (sync) pending = [.. active];
        await Task.WhenAll(pending).ConfigureAwait(false);
    }
}
