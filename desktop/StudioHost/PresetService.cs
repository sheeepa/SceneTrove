using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Validation.Contracts;
using static SceneTrove.StudioHost.LibraryScope;

namespace SceneTrove.StudioHost;

internal sealed partial class PresetService(LibraryScope scope,PresetStore store,CatalogStore catalog,INumericChecks numeric)
    : IExtensions
{
    sealed record Descriptor(string Id,string Publisher,uint Version,ushort Major,ushort Minor,ushort MinHost,ushort MaxHost,
        string Platform,string Entry,string[] Capabilities,string[] Permissions,string[] Dependencies,string Recipe,string Sha256);
    static readonly JsonSerializerOptions Options=new()
    {
        AllowDuplicateProperties=false,RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,PropertyNamingPolicy=JsonNamingPolicy.CamelCase,MaxDepth=12
    };
    readonly ConcurrentDictionary<string,CancellationTokenSource> active=[];
    readonly SemaphoreSlim queue=new(1);

    static string Digest(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    static bool Valid(string text) => text.Length is >=3 and <=52 && char.IsAsciiLetterLower(text[0]) &&
        !text.EndsWith('.') && !text.Contains("..") && text.All(c=>char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-');

    public string ReadDeclaration(string file)
    {
        var folder=FileIdentity.Plain(Path.GetDirectoryName(file)!);
        using var hold=FileIdentity.DirectoryHandle(folder);
        if(Path.GetExtension(file).ToLowerInvariant() is not (".json" or ".stcheck"))throw Error("InvalidInput");
        using var stream=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        var info=FileIdentity.Inspect(stream.SafeFileHandle,file,false);
        if (info.Length is <=0 or >32768) throw Error("InvalidInput");
        var bytes=new byte[(int)info.Length];
        stream.ReadExactly(bytes);
        return new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF');
    }

    CheckPackage Parse(string document)
    {
        try
        {
            if (Encoding.UTF8.GetByteCount(document)>32768) throw Error("InvalidInput");
            using var parsed=JsonDocument.Parse(document,new(){MaxDepth=12,AllowDuplicateProperties=false});
            if(parsed.RootElement.ValueKind!=JsonValueKind.Object)throw Error("InvalidInput");
            if(parsed.RootElement.TryGetProperty("format",out _))
            {
                var file=JsonSerializer.Deserialize<PresetFile>(document,Options)??throw Error("InvalidInput");
                if(file.Format!=1 || !Valid(file.Id) || !Valid(file.Publisher) || file.Version==0 ||
                   file.Rules is not {Length:>=1 and <=7} || file.Rules.Any(x=>x==null || PresetFile.Unit(x.Field)!=x.Unit))
                    throw Error("InvalidInput");
                numeric.Check(file.Rules.Select(x=>new NumericRule(x.Field,x.Min,x.Max,x.Required)).ToArray(),
                    new Dictionary<string,uint?>());
                return new(file.Id,file.Publisher,file.Version,1,0,["validate"],
                    file.Rules.Select(x=>new TestRule(x.Field,x.Min,x.Max,x.Required)).ToArray(),Digest(document));
            }
            var d=JsonSerializer.Deserialize<Descriptor>(document,Options)??throw Error("InvalidInput");
            if (!Valid(d.Id) || !Valid(d.Publisher) || d.Version==0 || d.Major!=1 || d.MinHost>1 || d.MaxHost<1 ||
                !OperatingSystem.IsWindows() || d.Platform!="windows-x64" || d.Entry!="builtin:validate-v1" ||
                d.Permissions is not ["measurements"] || d.Dependencies.Length!=0 || d.Capabilities.Length>8 ||
                !d.Capabilities.Contains("validate") || !d.Capabilities.All(Valid) ||
                Encoding.UTF8.GetByteCount(d.Recipe)>4096 || Digest(d.Recipe)!=d.Sha256)
                throw Error("CapabilityDenied");
            var rules=JsonSerializer.Deserialize<PresetRule[]>(d.Recipe,Options)??throw Error("InvalidInput");
            if (rules.Any(r=>r==null)) throw Error("InvalidInput");
            numeric.Check(rules.Select(r=>new NumericRule(r.Field,r.Min,r.Max,r.Required)).ToArray(),
                new Dictionary<string,uint?>());
            return new(d.Id,d.Publisher,d.Version,1,0,["validate"],
                rules.Select(r=>new TestRule(r.Field,r.Min,r.Max,r.Required)).ToArray(),Digest(document));
        }
        catch (Exception e) when (e is JsonException or ArgumentException or ReadFailure or NullReferenceException)
        { throw Error("InvalidInput"); }
    }

    public Task<CheckPreview> PreviewExtensionAsync(string document,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new CheckPreview(Parse(document)));
    }

    public Task<ExtensionSet> ValidatorsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var activeDefault=store.Default();
        return Task.FromResult(new ExtensionSet(store.All().Select(item =>
        {
            var package=Parse(item.Document);
            if (package.Digest!=item.Digest || package.Id!=item.Id || package.Publisher!=item.Publisher ||
                package.Version!=item.Version) throw Error("InvalidInput");
            return new CheckEntry(item.Id,item.Version,item.Enabled,item.Generation.ToString(),item.Failures,package){Default=item.Enabled && activeDefault==item.Id};
        }).ToArray()));
    }

    public Task<Registered> SetExtensionAsync(string id,string expected,string action,string? document,string op,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        PresetRecord? next=null;
        if (document!=null)
        {
            var p=Parse(document);
            next=new(p.Id,p.Publisher,p.Version,document,p.Digest,false,0,0);
        }
        return Task.FromResult(new Registered(store.Configure(id,long.Parse(expected),action,next,op).ToString()));
    }

    public async Task<CheckedAsset> ValidateAsync(CheckEntry entry,Asset item,string op,CancellationToken ct)
    {
        if (!Guid.TryParseExact(op,"N",out _)) throw Error("InvalidInput");
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (!active.TryAdd(op,cancel)) throw Error("Busy");
        try
        {
            await queue.WaitAsync(cancel.Token);
            try { return await ExecuteAsync(entry,item,op,cancel.Token); }
            finally { queue.Release(); }
        }
        finally { active.TryRemove(op,out _); }
    }

    async Task<CheckedAsset> ExecuteAsync(CheckEntry entry,Asset item,string op,CancellationToken ct)
    {
        var view=scope.Current(ct);
        var preset=store.All().SingleOrDefault(p=>p.Id==entry.Id && p.Enabled && p.Generation.ToString()==entry.Generation)
            ?? throw Error("CapabilityDenied");
        var asset=scope.Resolve(item.AssetId,ct);
        if (asset.Revision.ToString()!=item.Rev || view.Packs.Any(p=>p.Id==asset.PackId && p.Paused))
            throw Error("ScopeChanged");
        if (store.History(op) is {} prior)
        {
            if (prior.Id!=preset.Id || prior.Generation!=preset.Generation || prior.AssetId!=item.AssetId ||
                prior.Revision!=item.Rev) throw Error("OperationMismatch");
            if (prior.Result=="failed") throw Error("Blocked");
            return JsonSerializer.Deserialize<CheckedAsset>(prior.Result)??throw Error("InvalidInput");
        }
        var package=Parse(preset.Document);
        if (package.Digest!=preset.Digest || package.Id!=preset.Id) throw Error("Blocked");
        var rules=package.Rules.Select(r=>new PresetRule(r.Field,r.Low,r.High,r.Required)).ToArray();
        var info=catalog.Facts(asset);
        var values=rules.ToDictionary(r=>r.Field,r=>ReadValue(r.Field,asset,info));
        var bind=new PresetChallenge(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            long.Parse(view.Stamp.ScopeEpoch),long.Parse(view.Stamp.CatalogRev),preset.Generation);
        var expected=numeric.Check(package.Rules.Select(r=>new NumericRule(r.Field,r.Low,r.High,r.Required)).ToArray(),values);
        var reference=asset.Reference(view.Stamp.LibraryId);
        try
        {
            var result=await PresetProcess.RunAsync(new(bind,rules,values),ct);
            if (!result.States.SequenceEqual(expected.Select(e=>e.Status))) throw Error("Blocked");
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            store.Finish(preset,reference,view.Stamp,op,null);
            throw Error("Blocked");
        }
        scope.Verify(view.Stamp,ct);
        var actual=new CheckedAsset(op,entry.Id,entry.Generation,asset.Id,item.Rev,expected.Select(r=>
            new CheckReading(r.Field,r.Value,r.Low,r.High,r.Status)).ToArray());
        store.Finish(preset,reference,view.Stamp,op,JsonSerializer.Serialize(actual));
        return actual;
    }

    public Task StopValidationAsync(string operation,CancellationToken ct)
    {
        if (active.TryGetValue(operation,out var source))
            try { source.Cancel(); } catch(ObjectDisposedException) { }
        return Task.CompletedTask;
    }
}
