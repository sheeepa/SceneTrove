using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Contracts;
using static SceneTrove.Modules.Delivery.Domain.ProjectMapping;

namespace SceneTrove.Modules.Delivery.Application;

// Planning is pure. A matching file name or an old receipt alone is never evidence of an import.
public sealed class ProjectDecisions : IProjectDecisions
{
    static string Hash<T>(T value)=>Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    static bool Digest(string text)=>text is {Length:64} && text.All(char.IsAsciiHexDigit);
    static ReadFailure Invalid()=>new("invalid_input");

    static string Map(ProjectTarget target,DeliverySource input,HashSet<string> blockers)
    {
        if(!target.Compatible || target.Host is not ("ue" or "blender"))blockers.Add("unsupported_target");
        if(!Digest(input.Permission))blockers.Add("copy_not_approved");
        if(input.Bytes<=0 || !Digest(input.Digest))blockers.Add("unverified_file");
        if(!Relative(input.SourceKey))throw Invalid();
        if(Native(input.Format))
        {
            if(target.Host!="ue")blockers.Add("native_requires_ue");
            if(!VersionPair(input.Engine,out var from) || !VersionPair(target.Version,out var to))
                blockers.Add("unknown_engine");
            else if(from.CompareTo(to)>0 || from.Major!=to.Major)blockers.Add("engine_mismatch");
            if(input.Package is not {Length:>2} package || !package.StartsWith('/') ||
                !Relative(package[1..]) || !package[1..].Contains('/'))
            {
                blockers.Add("unknown_mount");
                return "";
            }
            string mount=package.Split('/')[1];
            if(!target.Mounts.Any(m=>Same(m,mount)))blockers.Add("missing_mount");
            if(!Same(mount,"Game") && !target.Plugins.Any(p=>Same(p,mount)))blockers.Add("missing_plugin");
            if(package[1..].Contains('.'))blockers.Add("ambiguous_name");
            return package+"."+input.Format;
        }
        if(input.Purpose=="object" && !target.Formats.Any(f=>Same(f,input.Format)))
            blockers.Add("unsupported_format");
        if(string.IsNullOrWhiteSpace(target.Preset))blockers.Add("missing_preset");
        if(!Relative(target.Destination))throw Invalid();
        // Remove only the internal source ID. Preserve relative references below that root.
        var key=input.SourceKey;
        if(key.Length>33 && key[32]=='/' && Guid.TryParseExact(key[..32],"N",out _))key=key[33..];
        return (target.Host=="ue"?"/Game/":"//")+target.Destination+"/"+key;
    }

    public DeliveryReview Review(ProjectTarget target,DeliverySource[] files,ProjectObject[] existing,CancellationToken ct)
    {
        if(files is not {Length:>0 and <=2048} || existing.Length>65536 ||
           files.Select(x=>x.SourceKey).Distinct().Count()!=files.Length ||
           files.Select(x=>x.Item).Distinct().Count()!=files.Length ||
           !Guid.TryParseExact(target.Project,"N",out _) || !Guid.TryParseExact(target.Session,"N",out _) ||
           files.Sum(x=>(long)x.Needs.Length)>16384)throw Invalid();
        var rows=files.ToDictionary(f=>f.SourceKey,StringComparer.Ordinal);
        var places=existing.ToLookup(o=>o.Mapping.Normalize(),StringComparer.OrdinalIgnoreCase);
        var denied=files.ToDictionary(f=>f.SourceKey,f=>f.Blockers.ToHashSet());
        var mapped=files.ToDictionary(f=>f.SourceKey,f=>Map(target,f,denied[f.SourceKey]));
        foreach(var clash in mapped.Where(p=>p.Value.Length!=0).GroupBy(p=>p.Value.Normalize(),
                    StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1))
            foreach(var p in clash)denied[p.Key].Add("mapping_conflict");
        var reverse=new Dictionary<string,List<string>>();
        foreach(var row in files)
        {
            foreach(var child in row.Needs)
            {
                if(!rows.ContainsKey(child)){denied[row.SourceKey].Add("missing_dependency");continue;}
                if(!reverse.TryGetValue(child,out var parents))reverse.Add(child,parents=[]);
                parents.Add(row.SourceKey);
            }
        }
        // Sort the reachable inputs once per item. Cycles are permitted and are counted once.
        var contributions=files.ToDictionary(f=>f.SourceKey,f=>Hash(new {f.Item,f.Permission,f.Purpose,
            f.Digest,f.Bytes,f.Engine,f.Package,Destination=mapped[f.SourceKey],Needs=f.Needs.Order(StringComparer.Ordinal)}));
        var signatures=new Dictionary<string,string>();
        var reused=new HashSet<string>();
        foreach(var input in files)
        {
            ct.ThrowIfCancellationRequested();
            var key=input.SourceKey;
            var seen=new HashSet<string>();
            var todo=new Stack<string>();
            todo.Push(key);
            while(todo.TryPop(out var current))
            {
                if(!seen.Add(current))continue;
                foreach(var child in rows[current].Needs)if(rows.ContainsKey(child))todo.Push(child);
            }
            var closure=Hash(new {target.Project,target.Version,target.Host,target.Preset,
                Parts=seen.Order(StringComparer.Ordinal).Select(p=>contributions[p])});
            signatures[key]=closure;
            var hits=places[mapped[key].Normalize()].Take(2).ToArray();
            if(hits.Length==0)continue;
            if(hits.Length!=1){denied[key].Add("mapping_conflict");continue;}
            var prior=hits[0];
            if(prior.Project!=target.Project || string.IsNullOrEmpty(prior.Owner) || prior.State!="saved")
                denied[key].Add("needs_reconcile");
            else if(prior.Modified || prior.Digest!=input.Digest || prior.Dependencies!=closure ||
                prior.Purpose!=input.Purpose || prior.Permission!=input.Permission)denied[key].Add("target_changed");
            else reused.Add(key);
        }
        var blocked=new Queue<string>(denied.Where(p=>p.Value.Count!=0).Select(p=>p.Key));
        while(blocked.TryDequeue(out var key))
        {
            ct.ThrowIfCancellationRequested();
            if(!reverse.TryGetValue(key,out var parents))continue;
            foreach(var parent in parents)
                if(denied[parent].Add("blocked_dependency") && denied[parent].Count==1)blocked.Enqueue(parent);
        }
        var results=files.Select(f=>new DeliveryPart(f,mapped[f.SourceKey],signatures[f.SourceKey],
            denied[f.SourceKey].Count>0?"blocked":reused.Contains(f.SourceKey)?"reuse":"create",
            denied[f.SourceKey].Order(StringComparer.Ordinal).ToArray(),f.Warnings)).ToArray();
        int creates=results.Count(r=>r.Action=="create");
        return new(target,results,creates,results.Count(r=>r.Action=="reuse"),results.Count(r=>r.Action=="blocked"),
            results.SelectMany(r=>r.Warnings).Distinct().ToArray(),results.Where(r=>r.Action=="create").Sum(r=>r.Source.Bytes));
    }
}
