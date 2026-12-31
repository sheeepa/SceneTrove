using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Application;
using SceneTrove.Modules.Library.Contracts;
using static SceneTrove.StudioHost.LibraryScope;

namespace SceneTrove.StudioHost;

internal sealed class ScanService(LibraryScope scope,ISourceFiles files,CatalogStore catalog,Inspection inspect) : IDisposable
{
    readonly SemaphoreSlim gate = new(1,1);
    IndexSession? session;
    SceneTrove.Modules.Catalog.Contracts.ScanLease? current;

    static ScanProgress Map(SceneTrove.Modules.Catalog.Contracts.ScanLease lease) =>
        new(lease.Operation,lease.SourceId,lease.Revision.ToString(),lease.Step.ToString(),lease.Seen,
            lease.Updated,lease.Blocked,lease.State);

    public Task<ScanProgress> Start(SourceItem source,string operation,CancellationToken ct) => Task.Run(async ()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            if (current?.State=="scanning") throw Error("Busy");
            var root=scope.Root(source.SourceId,long.Parse(source.Revision));
            session?.Dispose();
            session=new IndexSession(files,catalog,root,new PackPlanner(inspect.ExpectedReader));
            current=session.Start(operation);
            return Map(current);
        }
        finally { gate.Release(); }
    },ct);

    public Task<ScanProgress> Advance(ScanProgress progress,bool pause,CancellationToken ct,bool publish=false) => Task.Run(async ()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            if (session==null || current==null || Map(current)!=progress) throw Error("RevisionConflict");
            try { current=await session.AdvanceAsync(current,pause,ct,publish); }
            catch { current=null; throw; }
            finally { if (current?.State!="scanning") { session.Dispose(); session=null; } }
            return Map(current);
        }
        finally { gate.Release(); }
    },ct);

    public Task<Parsed> Parse(string id,string revision,CancellationToken ct) => Task.Run(async ()=>
    {
        await gate.WaitAsync(ct);
        try
        {
            var root=scope.Root(id,long.Parse(revision));
            int parsed=await inspect.InspectAsync(root,ct);
            return new Parsed(parsed);
        }
        finally { gate.Release(); }
    },ct);
    public void Dispose() { session?.Dispose(); gate.Dispose(); }
}
