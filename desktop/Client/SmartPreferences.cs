using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class SmartPreferences : ISmartPreferences
{
    sealed record Saved(int Schema,string Owner,string Terms,SmartOptions Options,
        string? CaptionTerms=null,string? AcceleratorTerms=null);
    readonly string legacyFile;
    readonly string captionTerms;
    readonly string acceleratorTerms;
    readonly string accountFile;
    readonly string owner;
    readonly string bundle;
    readonly string terms;
    readonly string directory;
    public SmartPreferences(string account,string home,string profileId,string program)
    {
        if(!Guid.TryParseExact(profileId,"N",out _))throw new InvalidDataException();
        directory=Path.TrimEndingDirectorySeparator(Path.GetFullPath(home));
        owner=profileId;
        cache=Path.Combine(account,"Shijing","ComponentCache");
        bundle=Path.Combine(Path.TrimEndingDirectorySeparator(Path.GetFullPath(program)),"Offline");
        var edition=typeof(SmartPreferences).Assembly;
        string DocumentHash(string name)
        {
            using var stream=edition.GetManifestResourceStream(name)??throw new InvalidDataException();
            return Convert.ToHexString(SHA256.HashData(stream));
        }
        // The common decision covers Search. Each optional role has a separate
        // agreement revision bound to its pinned package (including license files).
        string Bind(string scope,string role)=>Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(scope+"\n"+role+"\n"+PackSpec.Get(role).Seal)));
        terms=Bind(DocumentHash("Shijing.SmartTerms.md")+DocumentHash("Shijing.SmartPrivacy.md"),"Search");
        captionTerms=Bind("caption-local-v1","Caption");
        acceleratorTerms=Bind("accelerator-local-v1","Accelerator");
        var key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            owner+"\n"+directory.ToUpperInvariant())));
        legacyFile=Path.Combine(account,"Shijing","SmartEdition",key+".json");
        accountFile=Path.Combine(account,"Shijing","LightEdition",key+".json");
    }

    internal static void ImportDisplay(string account,string source,string bin)
    {
        var target=Path.Combine(bin,"LibraryData");
        var marker=Path.Combine(target,"NativeLibrary.id");
        LocalPaths.ValidateLocal(marker);
        using var input=ComponentPackage.ReadFile(marker);
        if(input.Length!=32)throw new InvalidDataException();
        var raw=new byte[32];
        input.ReadExactly(raw);
        var id=Encoding.ASCII.GetString(raw);
        var original=new SmartPreferences(account,source,id,bin).Read();
        var current=new SmartPreferences(account,target,id,bin);
        if(current.Stored()!=null)throw new InvalidDataException();
        // The new path must get its own opt-in. Do not resume the old background operation.
        current.Save(new SmartOptions(original.Consent==SmartConsent.Basic?SmartConsent.Basic:SmartConsent.Ask,
            original.Descriptions,original.Ranking,original.Automatic));
    }

    void CheckIdentity()
    {
        LocalPaths.ValidateLocal(directory);
        using var file=ComponentPackage.ReadFile(Path.Combine(directory,"NativeLibrary.id"));
        if(file.Length!=32)throw new InvalidDataException();
        Span<byte> id=stackalloc byte[32];
        file.ReadExactly(id);
        if(Encoding.ASCII.GetString(id)!=owner)throw new InvalidDataException();
    }

    static bool Valid(SmartOptions value)=>Enum.IsDefined(value.Consent) &&
        value.Ranking is "raw" or "fast" or "deep" && value.Recipe is 1 or 17 or 33 or 49 &&
        value.PendingCpu is null or 1 or 17;

    Saved? Stored(bool legacy=false)
    {
        CheckIdentity();
        var path=legacy?legacyFile:accountFile;
        LocalPaths.ValidateLocal(Path.GetDirectoryName(path)!);
        if(!Path.Exists(path))return null;
        using var file=ComponentPackage.ReadFile(path);
        if(file.Length is 0 or >4096)throw new InvalidDataException();
        Saved? stored;
        try
        {
            stored=JsonSerializer.Deserialize<Saved>(file,new JsonSerializerOptions{
                RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true});
        }
        catch(JsonException e){throw new InvalidDataException("Invalid smart preferences.",e);}
        if(stored==null || stored.Owner!=owner || stored.Schema!=(legacy?1:2) || !Valid(stored.Options))
            throw new InvalidDataException();
        return stored;
    }

    public SmartOptions Read()
    {
        var saved=Stored();
        bool legacy=saved==null;
        if(legacy)saved=Stored(true);
        if(saved==null)return new();
        var value=saved.Options;
        if(legacy || saved.Terms!=terms || value.Consent!=SmartConsent.Enabled)
        {
            // Keep the user's display and pause choices. Never migrate a grant or a queued job.
            return value with{Consent=value.Consent==SmartConsent.Basic?SmartConsent.Basic:SmartConsent.Ask,
                Recipe=1,PendingCpu=null,Caption=false,Accelerator=false};
        }
        var chosen=value with{Caption=value.Caption && saved.CaptionTerms==captionTerms,
                               Accelerator=value.Accelerator && saved.AcceleratorTerms==acceleratorTerms};
        return chosen with{
            Recipe=chosen.Recipe & (1 | (chosen.Caption?16:0) | (chosen.Accelerator?32:0)),
            PendingCpu=chosen.PendingCpu is int code && chosen.Permits(code)?code:null};
    }

    public void Save(SmartOptions selection)
    {
        if(!Valid(selection) || selection.Consent!=SmartConsent.Enabled &&
              (selection.Caption || selection.Accelerator || selection.PendingCpu!=null || selection.Recipe!=1) ||
            selection.Consent==SmartConsent.Enabled && !selection.Permits(selection.Recipe) ||
            selection.PendingCpu is int nextCode && !selection.Permits(nextCode))
            throw new InvalidDataException();
        var original=Stored();
        var dir=Path.GetDirectoryName(accountFile)!;
        Directory.CreateDirectory(dir);
        LocalPaths.ValidateLocal(dir);
        string next=Path.Combine(dir,Guid.NewGuid().ToString("N")+".pending");
        using(var file=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(file,new Saved(2,owner,terms,selection,
                selection.Caption?captionTerms:null,selection.Accelerator?acceleratorTerms:null));
            file.Flush(true);
        }
        if(original!=Stored())throw new IOException();
        File.Move(next,accountFile,original!=null);
    }

    public string BundledArchive(string role)
    {
        if(role is not ("Search" or "Caption"))throw new InvalidDataException();
        CheckIdentity();
        return FindLocal(role)?.Path??throw new IOException(TextOf("组件文件不可用。"));
    }

    string Image=>Directory.GetParent(Path.GetDirectoryName(bundle)!)!.FullName;

    Dictionary<string,string> Texts()
    {
        var manifest=Path.Combine(Image,"SHA256SUMS.txt");
        LocalPaths.ValidateLocal(manifest);
        using var file=ComponentPackage.ReadFile(manifest);
        if(file.Length>1024*1024)throw new InvalidDataException();
        using var reader=new StreamReader(file,Encoding.UTF8);
        var docs=new Dictionary<string,string>(StringComparer.Ordinal);
        while(reader.ReadLine() is {} line)
        {
            if(line.Length<75 || line[64..66]!="  " || !line[66..].StartsWith("Notices/",StringComparison.Ordinal))continue;
            var key=line[74..];
            if(key.Split('/').Any(part=>part is "" or "." or ".." || part.EndsWith('.') || part.EndsWith(' ')) ||
                key.Any(c=>char.IsControl(c) || c is '\\' or ':') || Path.IsPathRooted(key) ||
                key.Length>1024 || docs.Count>4096)throw new InvalidDataException();
            if(key!="Protocol.md" && !key.EndsWith(".rtf",StringComparison.OrdinalIgnoreCase))docs.Add(key,line[..64]);
        }
        return docs;
    }

    public string[] Documents()=>Texts().Keys.OrderBy(n=>n switch{
        "ThirdPartyNotices.md"=>0,"LICENSE"=>1,"NOTICE"=>2,"Privacy.md"=>3,_=>4})
        .ThenBy(n=>n,StringComparer.Ordinal).ToArray();

    public string Document(string name)
    {
        if(!Texts().TryGetValue(name,out var expected))throw new InvalidDataException();
        var path=Path.Combine(Image,"Notices",name.Replace('/',Path.DirectorySeparatorChar));
        LocalPaths.ValidateLocal(path);
        using var file=ComponentPackage.ReadFile(path);
        if(file.Length>4*1024*1024)throw new InvalidDataException();
        var data=new byte[file.Length];
        file.ReadExactly(data);
        if(!Convert.ToHexString(SHA256.HashData(data)).Equals(expected,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        return Encoding.UTF8.GetString(data);
    }

    public bool EditorBusy()
    {
        try
        {
            var apps=Process.GetProcesses();
            try
            {
                foreach(var p in apps)
                {
                    string name;
                    try{name=p.ProcessName;}
                    catch(InvalidOperationException){continue;}
                    if(name.StartsWith("UnrealEditor",StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("UE4Editor",StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("UnrealBuildTool",StringComparison.OrdinalIgnoreCase) ||
                       name.StartsWith("ShaderCompileWorker",StringComparison.OrdinalIgnoreCase))return true;
                }
                return false;
            }
            finally{foreach(var p in apps)p.Dispose();}
        }
        catch(Exception e) when(e is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {return true;}
    }
}

public sealed partial class CoreHost : IModelAccess
{
    ModelGrant? providers;
    static string ProviderRoute(ModelGrant grant)=>grant switch {
        {Search:false,Caption:false,Accelerator:false}=>"local-basic",
        {Search:false}=>throw new InvalidOperationException(),
        {Caption:true,Accelerator:true}=>"local-caption-gpu",
        {Caption:true}=>"local-caption",
        {Accelerator:true}=>"local-gpu",
        _=>"local-search"
    };
    public async Task UseProvidersAsync(ModelGrant grant,CancellationToken token,bool reload=false)
    {
        if(mode!="local")throw new InvalidOperationException();
        _=ProviderRoute(grant);
        await gate.WaitAsync(token);
        try
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            if(providers==grant && !reload)return;
            await CloseChannelAsync();
            providers=grant;
        }
        finally{gate.Release();}
    }
}
