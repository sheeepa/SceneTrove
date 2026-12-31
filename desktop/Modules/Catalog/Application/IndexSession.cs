using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.Modules.Catalog.Application;

// A scan owns an enumerator and a persisted lease. Each call advances one bounded batch.
// Never remove an old catalog because a root became unavailable halfway through enumeration.
public sealed class IndexSession(ISourceFiles files, IManagedCatalog catalog, LinkedRoot source, PackPlanner planner) : IDisposable
{
    readonly SemaphoreSlim step = new(1);
    readonly Dictionary<string,SourceFile> observed = new(StringComparer.Ordinal);
    Dictionary<string,SourceFile> reusable = new(StringComparer.Ordinal);
    readonly HashSet<string> existingIdentities=new(StringComparer.Ordinal);
    readonly HashSet<string> existingKeys=new(StringComparer.OrdinalIgnoreCase);
    IEnumerator<string>? entries;
    ScanLease? lease;
    PackOverride[] rules = [];
    readonly CancellationTokenSource lifetime = new();

    public ScanLease Start(string operation)
    {
        if (lease!=null || !files.Current(source)) throw new ReadFailure("not_available");
        var configured=catalog.Settings(source.Id).Rules;
        rules=configured.Where(rule=>rule.Action=="exclude" || (rule.Identity==null ||
            files.DirectoryMatches(source,rule.Folder,rule.Identity)) && (rule.Action!="merge" ||
            rule.TargetIdentity!=null && files.DirectoryMatches(source,rule.Value,rule.TargetIdentity))).ToArray();
        lease=catalog.Begin(source,operation);
        var old=catalog.Previous(source.Id,true);
        existingIdentities.UnionWith(old.Select(a=>a.File.Identity));
        existingKeys.UnionWith(old.Select(a=>a.File.Key));
        reusable=old.Select(x=>x.File).Concat(catalog.Staged(lease)).GroupBy(f=>f.Key)
            .ToDictionary(g=>g.Key,g=>g.Last(),StringComparer.Ordinal);
        entries=files.Enumerate(source,lifetime.Token).GetEnumerator();
        return lease;
    }

    Publication? Additions(List<SourceFile> batch)
    {
        // Only new entries can be safely published without a complete directory view.
        // A replacement, move or protected pack must wait for reconciliation.
        if (rules.Any(r=>r.Action is "hide" or "pause" or "merge")) return null;
        var fresh=batch.Where(f=>!existingIdentities.Contains(f.Identity) && !existingKeys.Contains(f.Key)).ToArray();
        if (fresh.Length==0) return null;
        if (!files.Current(source) || fresh.Any(file=>!files.Unchanged(source,file)))
            throw new ReadFailure("source_changed");
        var result=planner.Plan(source,fresh,catalog.PreviousPacks(source.Id),[],[],rules,
            folder=>files.RootIdentity(source.Path+"/"+folder),catalog.Facts);
        existingIdentities.UnionWith(fresh.Select(f=>f.Identity));
        existingKeys.UnionWith(fresh.Select(f=>f.Key));
        return result;
    }

    public async Task<ScanLease> AdvanceAsync(ScanLease expected,bool pause,CancellationToken ct,bool publish=false)
    {
        await step.WaitAsync(ct);
        try
        {
            if (entries==null || expected!=lease || expected.State!="scanning") throw new ReadFailure("stale_lease");
            if (pause) return lease=catalog.Checkpoint(lease,[],0,"paused");
            try
            {
                var batch=new List<SourceFile>();
                bool complete=false;
                var time=System.Diagnostics.Stopwatch.StartNew();
                int blocked=0;
                for (int i=0; i<64 && (i==0 || time.ElapsedMilliseconds<100); ++i)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!entries.MoveNext()) { complete=true; break; }
                    var key=entries.Current;
                    if (!Known(key) || rules.Any(r=>r.Action=="exclude" && Within(r.Folder,key))) continue;
                    var prior=reusable.GetValueOrDefault(key);
                    SourceFile file;
                    try
                    {
                        // Changed known files need strong evidence to preserve an earlier revision.
                        // New files can be listed without reading their payload.
                        if (publish && (prior==null || prior.Sha256.Length==0))
                        {
                            file=files.Discover(source,key);
                            if (prior!=file && existingIdentities.Contains(file.Identity))
                                file=await files.ObserveAsync(source,key,null,ct);
                        }
                        else file=await files.ObserveAsync(source,key,prior,ct);
                    }
                    catch (ReadFailure e) when (e.Code=="unsafe_file" && prior==null) { blocked++; continue; }
                    observed.Add(key,file);
                    batch.Add(file);
                }
                ct.ThrowIfCancellationRequested();
                var additions=publish && !complete ? Additions(batch) : null;
                lease=catalog.Checkpoint(lease,batch.ToArray(),blocked,"scanning",additions);
                if (!complete) return lease;
                if (!files.Current(source)) throw new ReadFailure("offline");
                var previous=catalog.Previous(source.Id,true);
                // A user may have retrieved a member while enumeration was still active.
                foreach (var item in previous)
                    if (item.File.Sha256.Length==64 && observed.TryGetValue(item.File.Key,out var found) &&
                        found.Sha256.Length==0 && found==(item.File with {Sha256=""}))
                        observed[item.File.Key]=item.File;
                var publication=planner.Plan(source,observed.Values.ToArray(),catalog.PreviousPacks(source.Id),
                    previous,catalog.Previous(source.Id),rules,
                    folder=>files.RootIdentity(source.Path + "/" + folder),catalog.Facts);
                foreach(var file in observed.Values)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!files.Unchanged(source,file)) throw new ReadFailure("source_changed");
                }
                return lease=catalog.Publish(lease,publication);
            }
            catch
            {
                if (lease.State=="scanning") lease=catalog.Checkpoint(lease,[],0,ct.IsCancellationRequested?"paused":"failed");
                throw;
            }
        }
        finally { step.Release(); }
    }

    public void Dispose()
    {
        lifetime.Cancel();
        entries?.Dispose();
        lifetime.Dispose();
        step.Dispose();
    }
}
