using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Formats;

/// <summary>One trusted image, one request, one system job. No worker survives cancellation or caller exit.</summary>
internal sealed class FormatWorker(string executable, string expectedSha256)
{
    static readonly SemaphoreSlim capacity = new(2, 2);
    readonly SemaphoreSlim slot = new(1, 1);

    public async Task<T> RunAsync<T>(Func<FormatPipe, CancellationToken, Task<T>> exchange, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new ReadFailure("platform_unverified");
        await slot.WaitAsync(ct).ConfigureAwait(false);
        var guards = new Stack<SafeFileHandle>();
        var held = new Stack<FileStream>();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bool acquired=false;
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            var token = deadline.Token;
            await capacity.WaitAsync(token).ConfigureAwait(false);
            acquired=true;
            const string expectedName="SceneTrove.SceneWorker.exe";
            if (Path.GetFileName(executable) != expectedName || expectedSha256 is not { Length: 64 }
                || !expectedSha256.All(char.IsAsciiHexDigit)) throw new ReadFailure("unverified_worker");
            var folder = FileIdentity.Plain(Path.GetDirectoryName(executable)!);
            if (!Path.Combine(folder, expectedName).Equals(executable, FileIdentity.Compare))
                throw new ReadFailure("unsafe_path");
            var parents = new Stack<string>();
            for (var p = new DirectoryInfo(folder); p != null; p = p.Parent) parents.Push(p.FullName);
            foreach (var path in parents)
            {
                var pin = FileIdentity.DirectoryHandle(path);
                guards.Push(pin);
                FileIdentity.Inspect(pin, path, true);
            }
            // Apphost alone does not identify a managed program. Keep its complete
            // non-framework load set pinned until the supervised child terminates.
            string[] bundle=
                ["SceneTrove.SceneWorker.exe","SceneTrove.SceneWorker.dll","SceneTrove.SceneWorker.deps.json",
                    "SceneTrove.SceneWorker.runtimeconfig.json","SharpGLTF.Core.dll","SharpGLTF.Runtime.dll","StbImageSharp.dll","TinyEXR.NET.dll",
                    "Clay.dll","Vector.dll","System.IO.Hashing.dll"];
            byte[] evidence=new byte[bundle.Length*32];
            for (int i=0;i<bundle.Length;i++)
            {
                var name=Path.Combine(folder,bundle[i]);
                var binary=new FileStream(name,FileMode.Open,FileAccess.Read,FileShare.Read,
                    65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
                held.Push(binary);
                var image=FileIdentity.Inspect(binary.SafeFileHandle,name,false);
                if (image.Length is <=0 or > (32<<20)) throw new ReadFailure("unverified_worker");
                var hash=await SHA256.HashDataAsync(binary,token).ConfigureAwait(false);
                hash.CopyTo(evidence,i*32);
                if (FileIdentity.Inspect(binary.SafeFileHandle,name,false)!=image) throw new ReadFailure("unverified_worker");
            }
            if (!Convert.ToHexString(SHA256.HashData(evidence))
                .Equals(expectedSha256,StringComparison.OrdinalIgnoreCase)) throw new ReadFailure("unverified_worker");

            var start = new ProcessStartInfo(executable)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.Environment.Clear();
            start.Environment["SystemRoot"] = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string framework=System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();
            start.Environment["DOTNET_ROOT_X64"]=Path.GetFullPath(Path.Combine(framework,"..","..",".."));
            start.Environment["DOTNET_EnableDiagnostics"]="0";
            start.Environment["DOTNET_PROCESSOR_COUNT"]="2";
            token.ThrowIfCancellationRequested();
            using var child = Process.Start(start) ?? throw new ReadFailure("format_worker_unavailable");
            try
            {
                using var supervisor = WorkerSupervisor.Attach(child, 768L << 20);
                using var registration = token.Register(supervisor.Dispose);
                child.PriorityClass = ProcessPriorityClass.BelowNormal;
                var errors = child.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
                var pipe = new FormatPipe(child.StandardOutput.BaseStream, child.StandardInput.BaseStream);
                var result = await exchange(pipe, token).ConfigureAwait(false);
                child.StandardInput.Close();
                await pipe.ExpectEndAsync(token).ConfigureAwait(false);
                await child.WaitForExitAsync(token).ConfigureAwait(false);
                await errors.ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (child.ExitCode != 0) throw new ReadFailure("format_worker_failed");
                return result;
            }
            finally
            {
                if (!child.HasExited)
                {
                    try { child.Kill(); }
                    catch (InvalidOperationException) { }
                    if (!child.WaitForExit(3000)) throw new ReadFailure("format_worker_failed");
                }
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        catch (Exception) when (deadline.IsCancellationRequested) { throw new ReadFailure("format_timeout"); }
        catch (ReadFailure) { throw; }
        catch (Exception) { throw new ReadFailure("format_worker_failed"); }
        finally
        {
            while (held.TryPop(out var input)) input.Dispose();
            while (guards.TryPop(out var handle)) handle.Dispose();
            if(acquired)capacity.Release();
            slot.Release();
        }
    }
}
