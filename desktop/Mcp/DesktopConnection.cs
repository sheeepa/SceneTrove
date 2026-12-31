using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using SceneTrove.ApplicationContracts;

namespace SceneTrove.Mcp;

// Per stdio session. A reconnect opens a new, unapproved peer; an interrupted call is never replayed.
internal sealed class DesktopConnection : IDisposable
{
    private readonly SemaphoreSlim connecting = new(1, 1);
    private readonly SemaphoreSlim capacity = new(4, 4);
    private readonly CancellationTokenSource stopping = new();
    private Peer? current;
    public bool Connected => current is {Open:true};

    public async Task<(ReadReply Reply, string? PairCode)> CallAsync(ReadCall call, CancellationToken ct)
    {
        if (!capacity.Wait(0, ct)) return (new("busy"), null);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct, stopping.Token);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            var peer = await ConnectAsync(deadline.Token);
            if (!peer.Authorized || call.Tool == "library_status")
            {
                // Before approval, send no user query, asset reference or cursor.
                var status = await peer.RequestAsync(new("library_status"), deadline.Token);
                peer.Authorized = status is { Error: null, Data: { ValueKind: JsonValueKind.Object } data } &&
                    data.TryGetProperty("ready", out var ready) && ready.ValueKind == JsonValueKind.True;
                if (!peer.Authorized || call.Tool == "library_status")
                    return (status, status.Error == "not_available" ? peer.PairCode : null);
            }
            var result = await peer.RequestAsync(call, deadline.Token);
            if (result.Error == "not_available") peer.Authorized = false;
            return (result, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (new("timeout"), null);
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException or
            InvalidDataException or ObjectDisposedException or JsonException or System.ComponentModel.Win32Exception)
        {
            return (new("library_not_ready"), null);
        }
        finally { capacity.Release(); }
    }

    private async Task<Peer> ConnectAsync(CancellationToken ct)
    {
        await connecting.WaitAsync(ct);
        try
        {
            if (current is { Open: true }) return current;
            if (!OperatingSystem.IsWindows()) throw new IOException();
            var pipe = new NamedPipeClientStream(".", ReadWire.PipeName, PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);
            try
            {
                await WaitForDesktopAsync(pipe,ct);
                ct.ThrowIfCancellationRequested();
                VerifyDesktop(pipe.SafePipeHandle);
                using var hello = CancellationTokenSource.CreateLinkedTokenSource(ct);
                hello.CancelAfter(TimeSpan.FromSeconds(3));
                await ReadWire.WriteAsync(pipe, new(0, Call: new("hello")), hello.Token);
                var frame = await ReadWire.ReadAsync(pipe, hello.Token);
                if (frame is not { Id: 0, Call: null, Cancel: false, Reply: { Error: null, Png: null,
                    Data: { ValueKind: JsonValueKind.Object } data } } ||
                    !data.TryGetProperty("pair_code", out var code) || code.ValueKind != JsonValueKind.String ||
                    code.GetString() is not { Length: 8 } value || !value.All(char.IsAsciiHexDigitUpper))
                    throw new InvalidDataException();
                ct.ThrowIfCancellationRequested();
                return current = new Peer(pipe, value);
            }
            catch { pipe.Dispose(); throw; }
        }
        finally { connecting.Release(); }
    }

    // The Windows pipe wait can occupy a pool worker for its entire timeout.
    // Probe only the local endpoint and yield between attempts so the SDK can
    // process stdio cancellation even with a small worker pool. Never retry a call.
    private static async Task WaitForDesktopAsync(NamedPipeClientStream pipe,CancellationToken ct)
    {
        long deadline=Environment.TickCount64+600;
        while(true)
        {
            ct.ThrowIfCancellationRequested();
            try { pipe.Connect(0); return; }
            catch (TimeoutException)
            {
                var remaining=deadline-Environment.TickCount64;
                if(remaining<=0) throw;
                await Task.Delay((int)Math.Min(40,remaining),ct).ConfigureAwait(false);
            }
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint processId);

    private static void VerifyDesktop(SafePipeHandle pipe)
    {
        if (!GetNamedPipeServerProcessId(pipe, out var pid) || pid is 0 or > int.MaxValue)
            throw new IOException();
        try
        {
            using var process = Process.GetProcessById((int)pid);
            var executable = process.MainModule?.FileName ?? throw new IOException();
            var name = Path.GetFileName(executable);
            if (name is not ("SceneTrove.Avalonia.exe"
                ) || !string.Equals(Path.Combine(AppContext.BaseDirectory, name), executable,
                    StringComparison.OrdinalIgnoreCase) || new FileInfo(executable).LinkTarget != null || process.HasExited)
                throw new UnauthorizedAccessException();
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { throw new IOException(); }
    }

    public void Dispose()
    {
        stopping.Cancel();
        current?.Dispose();
        stopping.Dispose();
    }

    private sealed class Peer : IDisposable
    {
        private readonly NamedPipeClientStream pipe;
        private readonly SemaphoreSlim sending = new(1, 1);
        private readonly ConcurrentDictionary<long, TaskCompletionSource<ReadReply>> pending = new();
        private long sequence;
        private int closed;
        public bool Open => Volatile.Read(ref closed) == 0;
        public string PairCode { get; }
        public volatile bool Authorized;

        public Peer(NamedPipeClientStream stream, string pairCode)
        {
            pipe = stream;
            PairCode = pairCode;
            _ = ReceiveAsync();
        }

        public async Task<ReadReply> RequestAsync(ReadCall call, CancellationToken ct)
        {
            var completion = new TaskCompletionSource<ReadReply>(TaskCreationOptions.RunContinuationsAsynchronously);
            long id;
            await sending.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                if (!Open) throw new IOException();
                id = ++sequence;
                pending.TryAdd(id, completion);
                await SendAsync(new(id, Call: call));
            }
            finally { sending.Release(); }

            try { return await completion.Task.WaitAsync(ct); }
            catch (OperationCanceledException)
            {
                if (pending.TryRemove(id, out _) && Open)
                {
                    await sending.WaitAsync();
                    try { if (Open) await SendAsync(new(id, Cancel: true)); }
                    catch (IOException) { } // Preserve this caller's cancellation.
                    finally { sending.Release(); }
                }
                throw;
            }
        }

        // Never interrupt half a frame on cancellation of one request.
        private async Task SendAsync(ReadFrame frame)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try { await ReadWire.WriteAsync(pipe, frame, deadline.Token); }
            catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or
                InvalidDataException or JsonException)
            {
                Dispose();
                throw new IOException();
            }
        }

        private async Task ReceiveAsync()
        {
            try
            {
                while (await ReadWire.ReadAsync(pipe, CancellationToken.None) is { } frame)
                {
                    if (frame is not { Id: > 0, Call: null, Cancel: false, Reply: { } reply }) break;
                    if (pending.TryRemove(frame.Id, out var completion)) completion.TrySetResult(reply);
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException or ObjectDisposedException) { }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref closed, 1) != 0) return;
            pipe.Dispose();
            foreach (var id in pending.Keys)
                if (pending.TryRemove(id, out var completion)) completion.TrySetResult(new("library_not_ready"));
        }
    }
}
