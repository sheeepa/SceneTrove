using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.UseCases;

public sealed partial class RelationService
{
    public async Task<ReferenceSummary> ReferencesAsync(AssetReference root,CatalogStamp stamp,
        IReadOnlySet<PackKey>? allowed,CancellationToken ct)
    {
        if (root.LibraryId!=stamp.LibraryId) throw new ReadFailure("not_available");
        var basis=await ReadAsync(ct).ConfigureAwait(false);
        if (basis.Stamp!=stamp) throw new ReadFailure("stale_snapshot");
        var selection=allowed?.ToHashSet();
        if (selection!=null && (selection.Count==0 || basis.Packs==null || !selection.IsSubsetOf(basis.Packs)))
            throw new ReadFailure("not_available");
        var packs=selection?.Select(x=>(x.SourceId,x.PackId)).ToHashSet();
        // Keep only granted endpoints before counting, traversing or applying a traversal budget.
        var rows=basis.Items.Where(x=>x.Current && x.Online && (packs==null || packs.Contains((x.SourceId,x.PackId))))
            .ToDictionary(x=>x.Asset);
        if(!rows.ContainsKey(root)) throw new ReadFailure("not_available");
        var groups=engine.Groups(basis,rows.Keys.ToHashSet());
        var identity=groups.SelectMany(g=>g.Members.Select(m=>(Member:m,g.Primary))).ToDictionary(p=>p.Member,p=>p.Primary);
        var edges=rows.Values.SelectMany(f=>f.Dependencies.Where(d=>d is {State:"resolved",Target:not null} &&
            rows.TryGetValue(d.Target.Value,out var target) && target.SourceId==f.SourceId)
            .Select(d=>(From:f.Asset,To:d.Target!.Value,d.Role))).Distinct().ToArray();
        var next=edges.ToLookup(e=>e.From,e=>(Key:e.To,e.Role));
        var prior=edges.ToLookup(e=>e.To,e=>(Key:e.From,e.Role));
        bool partial=basis.Truncated;
        int budget=4096;

        FileReference Map(AssetReference key,string role,int depth)
        {
            var r=rows[key];
            return new(key,r.PackId,r.Name,r.Kind,r.Format,role,depth);
        }

        FileReference[] Walk(AssetReference start,bool incoming)
        {
            var queue=new Queue<(AssetReference Key,int Depth)>();
            queue.Enqueue((start,0));
            var seen=new HashSet<AssetReference>{start};
            var result=new List<FileReference>();
            while (queue.TryDequeue(out var file))
            {
                ct.ThrowIfCancellationRequested();
                var item=rows[file.Key];
                partial|=item.Truncated || item.Dependencies.Any(x=>x.Target==null && x.State!="resolved");
                foreach(var edge in (incoming?prior:next)[file.Key].OrderBy(e=>e.Key.AssetId,StringComparer.Ordinal))
                {
                    if (--budget<0) { partial=true; return result.ToArray(); }
                    if (!seen.Add(edge.Key)) continue;
                    if (result.Count>=128) { partial=true; return result.ToArray(); }
                    result.Add(Map(edge.Key,edge.Role,file.Depth+1));
                    queue.Enqueue((edge.Key,file.Depth+1));
                }
            }
            return result.ToArray();
        }

        var inputs=Walk(root,false);
        var users=Walk(root,true);
        var shared=new List<SharedReference>();
        foreach (var file in inputs.Prepend(Map(root,"self",0)))
        {
            if (budget<0) break;
            var visible=(file.Asset==root ? users : Walk(file.Asset,true))
                .Where(p=>p.Kind is "model" or "staticMesh" or "blueprint")
                .DistinctBy(p=>identity.GetValueOrDefault(p.Asset,p.Asset)).ToArray();
            if (visible.Length>1) shared.Add(new(file,visible));
        }
        var group=groups.SingleOrDefault(g=>g.Members.Contains(root));
        var members=group?.Members.Select(m=>Map(m,m==group.Primary?"primary":
            m==group.Preferred?"preferred":"representation",0)).ToArray()??[];
        await CheckAsync(stamp,ct).ConfigureAwait(false);
        return new(inputs,users,shared.ToArray(),members,partial);
    }
}
