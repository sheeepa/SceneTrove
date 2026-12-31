using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;
using SceneTrove.Kernel;
using SceneTrove.Modules.Validation.Contracts;

namespace SceneTrove.Adapters.Platform;

public static class PresetProcess
{
    static async Task Send<T>(Stream output,T value,CancellationToken ct)
    {
        byte[] payload=JsonSerializer.SerializeToUtf8Bytes(value);
        if (payload.Length>16384) throw new InvalidDataException();
        byte[] header=new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header,payload.Length);
        await output.WriteAsync(header,ct);
        await output.WriteAsync(payload,ct);
        await output.FlushAsync(ct);
    }

    static async Task<T> Receive<T>(Stream input,CancellationToken ct)
    {
        byte[] header=new byte[4];
        await input.ReadExactlyAsync(header,ct);
        int length=BinaryPrimitives.ReadInt32LittleEndian(header);
        if(length is <1 or >16384) throw new InvalidDataException();
        byte[] bytes=new byte[length];
        await input.ReadExactlyAsync(bytes,ct);
        return JsonSerializer.Deserialize<T>(bytes)??throw new InvalidDataException();
    }

    public static async Task<PresetResult> RunAsync(PresetValues request,CancellationToken ct)
    {
        if(!OperatingSystem.IsWindows()) throw new ReadFailure("platform_unverified");
        var root=FileIdentity.Plain(AppContext.BaseDirectory);
        string exe=Path.Combine(root,"SceneTrove.PresetWorker.exe");
        using var pin=File.OpenHandle(exe);
        using var dll=File.OpenHandle(Path.ChangeExtension(exe,".dll"));
        FileIdentity.Inspect(pin,exe,false);
        FileIdentity.Inspect(dll,Path.ChangeExtension(exe,".dll"),false);
        var start=new ProcessStartInfo(exe)
        {
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=root,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        start.Environment.Clear();
        start.Environment["SystemRoot"]=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        start.Environment["DOTNET_EnableDiagnostics"]="0";
        start.Environment["DOTNET_PROCESSOR_COUNT"]="1";
        var runtime=new DirectoryInfo(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory());
        if (runtime.Parent?.Parent?.Name=="shared") start.Environment["DOTNET_ROOT"]=runtime.Parent.Parent.Parent!.FullName;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(3000);
        var token=timeout.Token;
        using var process=Process.Start(start)??throw new InvalidOperationException();
        try
        {
            using var job=WorkerSupervisor.Attach(process,96L<<20);
            process.BeginErrorReadLine();
            var sender=process.StandardInput.BaseStream;
            var receiver=process.StandardOutput.BaseStream;
            await Send(sender,request.Context,token);
            if (await Receive<PresetChallenge>(receiver,token)!=request.Context) throw new InvalidDataException();
            await Send(sender,request,token);
            var result=await Receive<PresetResult>(receiver,token);
            await process.WaitForExitAsync(token);
            if (process.ExitCode!=0 || result.Context!=request.Context || receiver.ReadByte()!=-1)
                throw new InvalidDataException();
            return result;
        }
        finally
        {
            if (!process.HasExited) { process.Kill(); await process.WaitForExitAsync(); }
        }
    }
}
