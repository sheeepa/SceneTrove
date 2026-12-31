using SceneTrove.Adapters.Formats;
using SceneTrove.Adapters.Textures;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Catalog.Domain;
using SceneTrove.Modules.Preview.Domain;

namespace SceneTrove.StudioHost;

// Bind the independent geometry pass to the companion allow-list of the first pass.
// Keep the measured source units and roles. A normalized render cannot establish a physical size.
internal sealed class StaticInspection(IFormatInspector metadata,MaterialReader? materials) : IFormatInspector
{
    public string? ExpectedReader(string key)=>materials!=null && CatalogPaths.Model(CatalogPaths.Extension(key))
        ?"static.net1":metadata.ExpectedReader(key);

    internal static bool Agrees(FormatObservation facts,MeshEvidence actual)
    {
        var names=facts.Parts.Where(p=>p.Role=="material").Select(p=>p.Label);
        if(!names.SequenceEqual(actual.Materials,StringComparer.Ordinal))return false;
        var spans=facts.Raw??facts.XyzMm.Select(n=>n.HasValue?(double)n.Value:double.NaN).ToArray();
        double expected=spans.Max(),observed=actual.Bounds.Max();
        if(spans.Length!=3 || spans.Any(v=>!double.IsFinite(v)) || expected<=0 || observed<=0)return false;
        // Integer millimetres have rounding uncertainty. Compare shape only, never infer a unit.
        double tolerance=.002+(facts.Raw==null?1/expected:0);
        return tolerance<=.05 && spans.Select((v,i)=>Math.Abs(v/expected-actual.Bounds[i]/observed)).All(d=>d<=tolerance);
    }

    public async Task<FormatObservation> InspectAsync(FormatRequest request,IFormatInputs inputs,CancellationToken ct)
    {
        var facts=await metadata.InspectAsync(request,inputs,ct).ConfigureAwait(false);
        if(materials==null || facts.Format is not ("OBJ" or "FBX" or "glTF" or "GLB"))return facts;
        var prior=facts with {Reader="compatibility"};
        if(facts.Status is not ("ready" or "implicitScene") || facts.Triangles is not (>0 and <=500000) ||
            facts.Slots is not (>0 and <=128) || facts.References.Any(d=>!d.Available || d.Bytes==null) ||
            request.Primary.Bytes+facts.References.Sum(d=>d.Bytes!.Value)>48L<<20)return prior;
        try
        {
            var scene=await materials.ReadAsync(request.Primary,inputs,facts.References,
                (int)facts.Triangles.Value,(int)facts.Slots.Value,ct).ConfigureAwait(false);
            if(scene.Evidence is {} proof && !Agrees(facts,proof))return prior;
            var mesh=new StaticMesh(MaterialReader.InspectionMesh(scene,ct),ct);
            var result=facts with {Reader=scene.Evidence?.Reader??"sharp-gltf"};
            if(!request.Preview || facts.PreviewPng!=null && (facts.PreviewReason=="rendered" || mesh.Maps==0))
                return result;
            var image=InspectionPass.Render(mesh,new(28,18,1,0,0,InspectionPass.Pass.Material,InspectionPass.Rig.Studio,-1),384,384,ct);
            if(image.Visible<20)return prior;
            return result with {PreviewPng=ModelArtwork.Encode(image.Bgra,384),
                PreviewReason=mesh.Maps>0?"rendered":"simplified"};
        }
        catch(ReadFailure e) when(e.Code is "unsupported_file" or "invalid_input" or "budget" or "unsupported_scene" or "no_preview" or "render_budget")
        {
            return prior;
        }
    }
}
