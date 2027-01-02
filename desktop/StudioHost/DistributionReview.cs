using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

internal sealed partial class MetadataExchange
{
    public AppBuildInfo Build=>new(session.Layout?.Edition??"development",
        session.Layout is not {} layout?"development":layout.Portable?"portable":
            Path.GetFileName(layout.Program).Equals("App",StringComparison.OrdinalIgnoreCase)?"installed-layout":"local",
        RuntimeInformation.ProcessArchitecture.ToString(),RuntimeInformation.FrameworkDescription,Adapters.Storage.LibraryDatabase.CurrentFormat,false);

    public Task<DiagnosticsPreview> PreviewDiagnosticsAsync(string parent,CancellationToken ct,string? client=null)=>
        Task.Run(async()=>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending=null;
                var view=scope.Browsable(ct);
                var book=await session.Documents.ReadMetadataAsync(view.Stamp,ct);
                byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(Build,new JsonSerializerOptions {WriteIndented=true});
                using var folder=new ArchiveFiles.Folder(parent);
                string ticket=Token();
                var path=Path.Combine(folder.Name,"Diagnostics-"+ticket);
                Outside(folder.Name,path);
                if(Path.Exists(path))throw new ReadFailure("conflict");
                ArchiveFiles.Space(folder.Name,bytes.Length);
                var plan=new SheetPreview(ticket,"diagnostics",false,Path.Combine(path,"Diagnostics.json"),1,Hash(bytes),[],[]);
                scope.Verify(view.Stamp,ct);
                pending=new(plan,view.Stamp,book.Version,[],client,folder.Identity.Value,bytes,null,null,Expires);
                return new DiagnosticsPreview(ticket,plan.File,Encoding.UTF8.GetString(bytes),plan.Digest);
            }
            finally {gate.Release();}
        },ct);
}
