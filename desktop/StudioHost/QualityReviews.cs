using System.Text.Json;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.StudioHost;

internal sealed partial class PresetService
{
    static uint? ReadValue(string field,StoredAsset asset,FormatObservation? info)=>field switch
    {
        "widthMm"=>(uint?)info?.XyzMm.ElementAtOrDefault(0),"depthMm"=>(uint?)info?.XyzMm.ElementAtOrDefault(1),
        "heightMm"=>(uint?)asset.HeightMm,"slots"=>info?.Slots,"triangles"=>info?.Triangles,
        "widthPx"=>(uint?)info?.Width,"heightPx"=>(uint?)info?.Height,_=>null
    };

    internal async Task<CheckEntry> GetAsync(string id,string generation,CancellationToken ct)=>
        (await ValidatorsAsync(ct)).Items.SingleOrDefault(p=>p.Id==id && p.Generation==generation && p.Info!=null)
            ??throw new ReadFailure("stale_snapshot");

    internal async Task<QualityBatch> ReviewAsync(string id,string generation,AssetReference[] selected,CancellationToken ct)
    {
        var entry=await GetAsync(id,generation,ct);
        if(!entry.Enabled)throw new ReadFailure("not_available");
        var view=scope.Current(ct);
        var packs=view.Packs.Where(p=>!p.Hidden && !p.Paused).Select(p=>p.Id).ToHashSet();
        var valid=view.Assets.Where(a=>a.Entry && packs.Contains(a.PackId)).ToDictionary(a=>a.Reference(view.Stamp.LibraryId));
        var rules=entry.Info!.Rules.Select(r=>new NumericRule(r.Field,r.Low,r.High,r.Required)).ToArray();
        var reports=new List<QualityReport>();
        foreach(var reference in selected)
        {
            ct.ThrowIfCancellationRequested();
            if(!valid.TryGetValue(reference,out var asset))throw new ReadFailure("not_available");
            scope.CheckEvidence(view,asset);
            var info=catalog.Facts(asset);
            var values=rules.ToDictionary(r=>r.Field,r=>ReadValue(r.Field,asset,info));
            var checks=numeric.Check(rules,values);
            var warnings=new List<string>();
            if(info==null || info.Status is not ("ready" or "matched" or "implicitScene"))warnings.Add("incomplete");
            if(info?.References.Any(r=>!r.Available)==true)warnings.Add("missing_reference");
            if(info?.Unreal!=null)warnings.Add("dynamic_unknown");
            int? textures=info?.References.Where(x=>x.Available && Extension(x.Key) is
                "exr" or "tga" or "hdr" or "png" or "jpg" or "jpeg").Select(x=>x.Key).Distinct().Count();
            reports.Add(new(reference,asset.Name,info?.Format??Extension(asset.File.Key),checks,asset.File.Bytes,
                textures,info?.Unreal?.Engine,warnings.ToArray()));
        }
        _=await GetAsync(id,generation,ct);
        scope.Verify(view.Stamp,ct);
        return new(id,generation,reports.ToArray());
    }
}

internal sealed partial class MetadataExchange
{
    public Task<QualityBatch> ReviewQualityAsync(string id,string generation,AssetReference[] selected,CancellationToken ct)
    {
        var picks=Picks(selected);
        return Task.Run(()=>session.Quality.ReviewAsync(id,generation,picks,ct),ct);
    }

    async Task<byte[]> QualityBytesAsync(string id,string generation,AssetReference[] selected,CancellationToken ct)
    {
        object data=selected.Length==0?PresetFile.From((await session.Quality.GetAsync(id,generation,ct)).Info!):
            await session.Quality.ReviewAsync(id,generation,selected,ct);
        byte[] output=JsonSerializer.SerializeToUtf8Bytes(data,new JsonSerializerOptions
            {PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true});
        if(output.Length>MetadataTable.MaxBytes)throw new ReadFailure("limit_exceeded");
        return output;
    }

    public Task<SheetPreview> ExportQualityAsync(string folder,string id,string generation,AssetReference[] selected,
        CancellationToken ct,string? client=null)
    {
        AssetReference[] picks=selected.Length==0?[]:Picks(selected);
        return Task.Run(async()=>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending=null;
                var view=scope.Browsable(ct);
                var names=Resolve(view,picks);
                var data=await QualityBytesAsync(id,generation,picks,ct);
                var token=Token();
                using var parent=new ArchiveFiles.Folder(folder);
                var target=Path.Combine(parent.Name,"Quality-"+token);
                Outside(parent.Name,target);
                if(Path.Exists(target))throw new ReadFailure("conflict");
                ArchiveFiles.Space(parent.Name,data.Length);
                string file=picks.Length==0?"Preset.json":"Report.json";
                var preview=new SheetPreview(token,"quality",false,Path.Combine(target,file),Math.Max(picks.Length,1),
                    Hash(data),[],picks.Select(r=>names[r]).ToArray());
                var book=await session.Documents.ReadMetadataAsync(view.Stamp,ct);
                scope.Verify(view.Stamp,ct);
                pending=new(preview,view.Stamp,book.Version,picks,client,parent.Identity.Value,data,null,null,Expires,
                    QualityId:id,QualityGeneration:generation);
                return preview;
            }
            finally {gate.Release();}
        },ct);
    }
}
