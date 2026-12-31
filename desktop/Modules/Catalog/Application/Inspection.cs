using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.Modules.Catalog.Application;

public sealed class Inspection(IFormatInspector inspector,IInputFactory factory,IManagedCatalog catalog,ISourceFiles files)
{
    public string? ExpectedReader(string key)=>inspector.ExpectedReader(key);
    public async Task<int> InspectAsync(LinkedRoot source,CancellationToken ct)
    {
        var snapshot=catalog.Snapshot();
        var current=snapshot.Assets.Where(a=>a.SourceId==source.Id).ToArray();
        var pending=current.Where(a=>a.State=="pending").OrderByDescending(a=>a.Kind=="model").Take(6).ToArray();
        if (pending.Length==0)
        {
            catalog.ClassifyImages(snapshot.Stamp,source.Id);
            return 0;
        }
        var map=current.ToDictionary(a=>a.File.Key,a=>a.File,StringComparer.Ordinal);
        var byKey=current.ToDictionary(a=>a.File.Key,StringComparer.Ordinal);
        var verified=new Dictionary<string,VerifiedContent>(StringComparer.Ordinal);
        var results=new List<InspectionResult>();
        var consumed=new HashSet<string>(StringComparer.Ordinal);
        foreach(var asset in pending)
        {
            ct.ThrowIfCancellationRequested();
            await using var inputs=factory.For(source,map);
            var file=asset.File;
            var primary=file.Sha256.Length==0
                ? await inputs.FindAsync(file.Key,ct) ?? throw new ReadFailure("stale_snapshot")
                : new FormatFile(file.Key,file.Bytes,file.Sha256);
            FormatObservation observation;
            try { observation=await inspector.InspectAsync(new(primary),inputs,ct); }
            catch(ReadFailure e) when(e.Code is "unsupported" or "invalid_input" or "budget" or "invalid_format" or "unsupported_format")
            {
                observation=new(e.Code,Extension(file.Key),asset.Kind,"","","",[null,null,null],null,null,null,null,null,
                    null,null,null,null,"",[],[],null,e.Code,null);
            }
            foreach(var dependency in observation.References.Where(d=>d.Available))
            {
                if (Image(Extension(dependency.Key))) consumed.Add(dependency.Key);
                if (byKey.TryGetValue(dependency.Key,out var dep) && dep.File.Sha256.Length==0)
                {
                    var proof=await inputs.FindAsync(dependency.Key,ct);
                    if(proof==null || proof.Sha256!=dependency.Sha256 || proof.Bytes!=dependency.Bytes)
                        throw new ReadFailure("stale_snapshot");
                    verified[dep.Id]=new(dep,proof.Sha256);
                }
            }
            string kind=observation.Kind;
            if (string.IsNullOrWhiteSpace(kind)) kind=asset.Kind;
            if (kind=="blueprint" && observation.Unreal?.Components is not > 0) kind="blueprintClass";
            if (kind=="image" && (asset.Kind=="mapImage" || consumed.Contains(file.Key))) kind="mapImage";
            var row=asset with
            {
                File=file with {Sha256=primary.Sha256},
                Kind=kind,Entry=Selectable(kind),HeightMm=observation.XyzMm.ElementAtOrDefault(2) is >0 and int height ? height : null,
                Components=observation.Unreal?.Components is >0 and int count ? count :
                    observation.Instances is >0 and <=int.MaxValue ? (int?)observation.Instances : null,State=observation.Status,Signature=ExpectedReader(file.Key)??observation.Reader??"managed.v2"
            };
            inputs.Check();
            results.Add(new(row,observation));
        }
        ct.ThrowIfCancellationRequested();
        if (results.Any(r => !files.Unchanged(source,r.Asset.File))) throw new ReadFailure("stale_snapshot");
        if (verified.Values.Any(d=>!files.Unchanged(source,d.Before.File))) throw new ReadFailure("stale_snapshot");
        catalog.PublishFacts(snapshot.Stamp,results.ToArray(),verified.Values.ToArray());
        return results.Count;
    }
}
