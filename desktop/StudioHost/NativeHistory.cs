using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

internal sealed partial class ProjectDelivery
{
    sealed record SeenPackage(string Mount,string Class,string Sha256,string Action,string Owner);
    sealed record ReopenedPackages(int Version,string Event,string Operation,string Host,
        [property:JsonPropertyName("host_version")]string VersionName,string Target,string Descriptor,string Manifest,
        string CreatedBy,string ObservedBy,[property:JsonPropertyName("verified_utc")]long Time,SeenPackage[] Packages);

    async Task<HostOffer> InspectPackagesAsync(AssetReference[] selected,string path,string? client,CancellationToken ct)
    {
        var source=await inputs.ReadAsync(selected,false,ct,true);
        var expected=NativeSet.Prepare(owner,source,false);
        var file=new FileInfo(FileIdentity.Plain(path,true));
        if(file.Name!="reopened.json" || file.Directory is not {Parent:{Name:"SceneTrove",Parent:{Name:"Saved",Parent:{} root}}} folder ||
            !Guid.TryParseExact(folder.Name,"N",out _))throw Unavailable();
        var inputsByName=source.Inputs.ToDictionary(p=>p.SourceKey);
        var all=source.Inputs.Select(s=>s.Item).ToArray();
        async Task<(string Target,string Digest,ReopenedPackages Data,string Id)> Verify(CancellationToken token)
        {
            using var host=new ArchiveFiles.Folder(root.FullName);
            string key="Saved/SceneTrove/"+folder.Name+"/reopened.json";
            var raw=host.Small(key,65536);
            ReopenedPackages data;
            try {data=JsonSerializer.Deserialize<ReopenedPackages>(raw,Wire)??throw Unavailable();}
            catch(JsonException){throw Unavailable();}
            string name=Path.GetFileName(data.Target);
            if(data.Version!=1 || data.Host!="ue" || data.VersionName!="5.9.0" || data.Event!="reopened" ||
                !ArchiveFiles.Key(name) || !name.EndsWith(".uproject",StringComparison.OrdinalIgnoreCase) ||
                data.Operation!=folder.Name || !Guid.TryParseExact(data.CreatedBy,"N",out var a) ||
                !Guid.TryParseExact(data.ObservedBy,"N",out var b) || a==b || b==Guid.Empty || a==Guid.Empty ||
                data.Time<1 || data.Time>DateTimeOffset.UtcNow.ToUnixTimeSeconds()+60 ||
                data.Packages.Length!=all.Length || data.Packages.Any(x=>x==null))throw Unavailable();
            var target=Path.Combine(host.Name,name);
            if(data.Target.Replace('/','\\')!=target)throw Unavailable();
            string id=ArchivePreflight.Hash(Encoding.UTF8.GetBytes(target.ToLowerInvariant()));
            owner.Catalog.RequireArchive(source.Stamp,data.Operation,data.Manifest,all,data.Host,id);
            await using var project=host.Open(name);
            if(project.Length is <1 or >67108864 ||
                Convert.ToHexStringLower(await SHA256.HashDataAsync(project,token))!=data.Descriptor)throw Stale();
            var pending=expected.Entries.ToDictionary(e=>e.Mount);
            foreach(var row in data.Packages)
            {
                if(!pending.Remove(row.Mount,out var entry) || row.Class!=entry.Class ||
                    row.Action is not ("create" or "reuse") || !Guid.TryParseExact(row.Owner,"N",out _) ||
                    (row.Action=="create")!=(row.Owner==data.Operation) ||
                    row.Sha256!=inputsByName[entry.Name].Digest)throw Stale();
                await using var package=host.Open("Content/"+entry.Mount[6..]+".uasset");
                if(package.Length!=inputsByName[entry.Name].Bytes ||
                    Convert.ToHexStringLower(await SHA256.HashDataAsync(package,token))!=row.Sha256)throw Stale();
            }
            if(pending.Count!=0 || !host.Small(key,65536).SequenceEqual(raw))throw Stale();
            return (target,ArchivePreflight.Hash(raw),data,id);
        }
        var checkedReport=await Verify(ct);
        var doc=checkedReport.Data;
        string ticket=Token();
        return Remember(new(ticket,"receipt",checkedReport.Target,doc.Packages.Select(x=>x.Mount+" · "+x.Action).ToArray(),0),
            client,source,async token=>
            {
                var current=await Verify(token);
                if(current.Digest!=checkedReport.Digest || current.Id!=checkedReport.Id)throw Stale();
                var rows=new Dictionary<AssetReference,string>();
                foreach(var entry in expected.Entries)
                {
                    var fact=doc.Packages.Single(r=>r.Mount==entry.Mount);
                    var item=inputsByName[entry.Name].Item;
                    var label=entry.Mount+"."+entry.Mount.Split('/')[^1];
                    rows.Add(item,JsonSerializer.Serialize(new HostEvidence(item,doc.Operation,"ue",doc.VersionName,
                        current.Id,label,"uasset",fact.Action,doc.Time)));
                }
                token.ThrowIfCancellationRequested();
                owner.Catalog.SaveHostUsage(source.Stamp,doc.Operation,doc.Manifest,current.Id,rows);
                int added=doc.Packages.Count(f=>f.Action=="create");
                return new(ticket,"historical_receipt",added,rows.Count-added,0,0,false);
            });
    }
}
