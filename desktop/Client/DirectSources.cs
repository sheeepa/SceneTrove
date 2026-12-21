using System.Text.RegularExpressions;
using Shijing.Contracts;

namespace Shijing.Client;

internal sealed record Split(string Name,long Offset,long Bytes,string Sha256,string Model,
    string HF,string MS,string[] Blocks)
{
    public ArchivePin Pin(string role)=>new(role,Bytes,Sha256);
}

internal sealed record Piece(Split File,DownloadCatalog.Source[] Sources,string? Local)
{
    public TransferCache Cache(string root,string role)=>new(Path.Combine(root,"Parts"),File.Pin(role),File);
}

public sealed partial class DownloadCatalog
{
    const string Tag="v1.0.0-beta.15";
    string? repository;
    string? runtimeDirectory;
    internal bool Separated=>runtimeDirectory!=null;

    public static DownloadCatalog Direct(string? repo,string directory)
    {
        if(repo!=null && (!Regex.IsMatch(repo,@"\A[a-zA-Z0-9][a-zA-Z0-9-]{0,38}/[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,99}\z") ||
            repo.Contains("..") || repo.EndsWith(".git",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException();
        return new DownloadCatalog([]){repository=repo,runtimeDirectory=directory};
    }

    internal Piece[] Parts(string role,string region)
    {
        var parts=DirectPins.Files(role);
        if(parts.Length==0)return [];
        var list=new List<Piece>();
        foreach(var item in parts)
        {
            Source Line(string name,string url,params string[] redirects)=>
                new(role,name,url,redirects,item.Sha256,item.Bytes);
            if(item.Offset==-1)
            {
                const string root="https://files.pythonhosted.org/packages/a9/e4/cacef8ad8570b4ae2b850f3eaab86be0b0296fc9683bdcd9ae8e10be7ecb/";
                list.Add(new(item,[Line("openmp",root+item.Name)],null));
                continue;
            }
            if(item.Offset==0)
            {
                if(repository!=null)
                {
                    var url=$"https://github.com/{repository}/releases/download/{Tag}/{item.Name}";
                    list.Add(new(item,[Line("runtime",url,"release-assets.githubusercontent.com",
                        "objects.githubusercontent.com","github-releases.githubusercontent.com")],null));
                }
                else
                {
                    var path=Path.Combine(runtimeDirectory!,item.Name);
                    LocalPaths.ValidateLocal(path);
                    if(!File.Exists(path) || new FileInfo(path).Length!=item.Bytes)return [];
                    list.Add(new(item,[],path));
                }
                continue;
            }
            var ms=Line("mainland",$"https://modelscope.cn/models/{item.Model}/resolve/{item.MS}/{item.Name}",
                "www.modelscope.cn","cdn-lfs-cn-1.modelscope.cn","cdn-lfs-cn-2.modelscope.cn");
            var hf=Line("international",$"https://huggingface.co/{item.Model}/resolve/{item.HF}/{item.Name}",
                "us.aws.cdn.hf.co","cas-bridge.xethub.hf.co","cdn-lfs.hf.co","cdn-lfs-us-1.hf.co");
            list.Add(new(item,region switch{"auto"=>[ms,hf],"mainland"=>[ms],"international"=>[hf],
                _=>throw new InvalidDataException()},null));
        }
        return list.ToArray();
    }
}

public sealed partial class PackDownloads
{
    DownloadPlan DirectPlan(ArchivePin pin,string region,TransferCache whole)
    {
        var parts=catalog.Parts(pin.Role,region);
        var sources=parts.SelectMany(p=>p.Sources).ToArray();
        var names=sources.SelectMany(s=>s.RedirectHosts.Prepend(new Uri(s.Url).IdnHost)).Distinct().ToArray();
        long saved=0;
        foreach(var piece in parts)
        {
            var slots=piece.Cache(cache,pin.Role);
            saved+=piece.Local!=null || slots.Complete?piece.File.Bytes:slots.Staged();
        }
        long transfer=parts.Length==0?pin.Bytes:parts.Sum(p=>p.File.Bytes);
        if(whole.Complete)saved=transfer;
        var left=transfer-saved;
        var drive=new DriveInfo(Path.GetPathRoot(cache)!);
        var data=new DriveInfo(Path.GetPathRoot(library)!);
        bool same=drive.Name.Equals(data.Name,StringComparison.OrdinalIgnoreCase);
        long installed=PackSpec.Get(pin.Role).Bytes;
        long peak=whole.Complete?0:left+transfer;
        if(same)peak=Math.Max(peak,left+installed);
        return new(pin.Role,region,names,transfer,saved,peak,installed,same,
            space(drive)>=peak+Margin && space(data)>=installed+Margin,whole.Complete);
    }

    async Task<PackFile> Combine(DownloadPlan request,ArchivePin pin,TransferCache whole,
        IProgress<TransferProgress> progress,CancellationToken token)
    {
        var parts=catalog.Parts(pin.Role,request.Region);
        if(parts.Length<2 || parts.Sum(p=>p.File.Bytes)!=request.Bytes)throw new InvalidDataException();
        var files=new List<PackFile>();
        long before=0,received=0;
        foreach(var part in parts)
        {
            token.ThrowIfCancellationRequested();
            var file=part.File;
            if(part.Local!=null)
            {
                using var input=ComponentPackage.ReadFile(part.Local);
                file.Pin(pin.Role).Verify(input,new Quiet(),token);
                files.Add(new(pin.Role,part.Local,file.Bytes));
            }
            else
            {
                var store=part.Cache(cache,pin.Role);
                using var lease=store.Lock();
                long earlier=received;
                var report=new Relay(p=>{
                    received=earlier+p.Received;
                    if(p.Phase=="assembling" || p.Phase=="checking")
                        progress.Report(p with{Phase="checking",Host=file.Name,Received=received});
                    else progress.Report(p with{Done=before+p.Done,Total=request.Bytes,Received=received});
                });
                files.Add(await Receive(file.Pin(pin.Role),store,part.Sources,store.Complete?file.Bytes:store.Staged(),
                    report,token));
            }
            before+=file.Bytes;
        }
        var result=whole.Compose(parts.Select(p=>p.File).ToArray(),files.ToArray(),
            n=>progress.Report(new("assembling","",n,pin.Bytes,received)),token);
        // The final cache is now durable. Keep external files and any unrecognized data.
        foreach(var part in parts.Where(p=>p.Local==null))
        {
            try
            {
                var store=part.Cache(cache,pin.Role);
                using var lease=store.Lock();
                store.Clear(CancellationToken.None);
            }
            catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException){}
        }
        return result;
    }

    sealed class Quiet:IProgress<ComponentProgress>{public void Report(ComponentProgress value){}}
    sealed class Relay(Action<TransferProgress> report):IProgress<TransferProgress>
    {
        public void Report(TransferProgress value)=>report(value);
    }
}
