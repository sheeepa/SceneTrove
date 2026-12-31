using SceneTrove.Adapters.Platform;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;
namespace SceneTrove.Adapters.Models;

// Only the trusted program's embedded worker is sent down the bootstrap pipe.
// No path, environment, interpreter option or script originates in a query.
internal sealed class ModelWorker : IDisposable
{
    readonly Process process;
    readonly WorkerSupervisor job;
    readonly SafeFileHandle scratch;
    readonly byte[] script;
    bool started;
    bool disposed;

    public ModelWorker(string search, string directory, string temp, byte[] program, string? accelerator, ModelJob.Desktop? approved=null)
    {
        ModelJob.MemoryCheck();
        if(approved!=null && accelerator!=null)throw new ReadFailure("busy");
        ModelJob.CheckEditor(approved,start:true);
        var systemRoot = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var start = new ProcessStartInfo(Path.Combine(search, "python", "python.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = directory,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        script = program;
        foreach (var arg in new[] { "-I", "-B", "-S", "-u", "-X", "utf8", "-c",
            $"import sys;exec(compile(sys.stdin.buffer.read({script.Length}),'worker','exec'))" })
            start.ArgumentList.Add(arg);
        var env = start.Environment;
        env.Clear();
        env["SystemRoot"] = env["WINDIR"] = systemRoot;
        env["PATH"] = Path.Combine(systemRoot, "System32");
        env["USERPROFILE"] = env["TEMP"] = env["TMP"] = env["APPDATA"] = env["LOCALAPPDATA"] = temp;
        env["HF_HOME"] = Path.Combine(temp, "hf");
        env["HF_HUB_OFFLINE"] = env["TRANSFORMERS_OFFLINE"] = env["HF_HUB_DISABLE_TELEMETRY"] = "1";
        env["TOKENIZERS_PARALLELISM"] = "false";
        env["CUDA_VISIBLE_DEVICES"] = accelerator == null ? "-1" : "0";
        env["OMP_NUM_THREADS"] = env["MKL_NUM_THREADS"] = approved==null?"2":"1";
        env["MKL_DYNAMIC"] = "FALSE";
        env["NUMEXPR_NUM_THREADS"] = env["OPENBLAS_NUM_THREADS"] = "1";
        if (accelerator != null)
        {
            env["SCENETROVE_ACCELERATOR"] = accelerator;
            env["SCENETROVE_BUILD_DTYPE"] = "fp32";
        }
        scratch = ModelFiles.PinDirectory(temp);
        try
        {
            process = Process.Start(start) ?? throw new ReadFailure("model_unavailable");
            try
            {
                process.PriorityClass = ProcessPriorityClass.BelowNormal;
                job = ModelJob.Supervise(process);
                _ = process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            }
            catch
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                process.Dispose();
                throw;
            }
        }
        catch { scratch.Dispose(); throw; }
    }

    public async Task<byte[]> CallAsync(byte[] header, byte[][] images, bool background, TimeSpan timeout, CancellationToken ct,ModelJob.Desktop? approved=null)
    {
        if (header.Length > 262144) throw new ReadFailure("invalid_input");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        using var stop = deadline.Token.Register(job.Dispose);
        var exchange = ExchangeAsync(header, images, deadline.Token);
        try
        {
            if (background || approved!=null)
            {
                while (!exchange.IsCompleted)
                {
                    var delay = Task.Delay(350, deadline.Token);
                    if (await Task.WhenAny(exchange, delay) == delay)
                    {
                        deadline.Token.ThrowIfCancellationRequested();
                        ModelJob.CheckEditor(background?null:approved);
                    }
                }
            }
            var result = await exchange.WaitAsync(deadline.Token);
            if(approved!=null)ModelJob.CheckEditor(approved);
            deadline.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch
        {
            deadline.Cancel();
            try { await exchange; }
            catch (Exception) { /* The first failure owns the request. */ }
            ct.ThrowIfCancellationRequested();
            throw;
        }
    }

    async Task<byte[]> ExchangeAsync(byte[] header, byte[][] images, CancellationToken ct)
    {
        var writer = process.StandardInput.BaseStream;
        if (!started) { await writer.WriteAsync(script, ct); started = true; }
        await writer.WriteAsync(header, ct);
        await writer.WriteAsync("\n"u8.ToArray(), ct);
        foreach (var image in images) await writer.WriteAsync(image, ct);
        await writer.FlushAsync(ct);
        var reader = process.StandardOutput.BaseStream;
        byte[] bytes = new byte[524288];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int n = await reader.ReadAsync(bytes.AsMemory(offset), ct);
            if (n == 0) break;
            int end = Array.IndexOf(bytes, (byte)'\n', offset, n);
            offset += n;
            if (end == offset - 1) return bytes[..end];
            if (end != -1) break;
        }
        throw new ReadFailure("model_unavailable");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        job.Dispose();
        try { if (!process.WaitForExit(3000)) process.Kill(entireProcessTree: true); }
        finally { process.Dispose(); scratch.Dispose(); }
    }
}
