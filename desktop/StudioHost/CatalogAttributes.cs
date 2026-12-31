using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.StudioHost;

internal sealed class CatalogAttributes
{
    readonly IReadOnlyDictionary<string,QueryFact> facts;
    readonly Func<SceneTrove.Modules.Library.Contracts.LinkedRoot,SceneTrove.Modules.Library.Contracts.SourceFile,bool> current;
    readonly Dictionary<string,SceneTrove.Modules.Library.Contracts.LinkedRoot> roots;
    readonly Dictionary<(string Source,string Key),StoredAsset> files;
    readonly HashSet<(string Source,string Key)> controls=[];
    readonly HashSet<(string Source,string Key)> colors=[];
    // These are file-channel conventions, not query terms. A mapped base-color
    // slot is authoritative. Never inspect a display title, directory or query.
    static readonly HashSet<string> ChannelSuffixes=new(StringComparer.OrdinalIgnoreCase)
    {
        "ao","occlusion","orm","rma","mra","arm","normal","normals","normalgl","normaldx","nor",
        "nrm","n","roughness","rough","metallic","metalness","metal","mask","masks","height",
        "bump","displacement","disp","opacity","alpha","specular","gloss","glossiness","hdri"
    };

    public CatalogAttributes(LibraryScope scope,CatalogStore store,Inventory view,string[]? approved,CancellationToken ct)
        : this(view,store.QueryFacts(view.Stamp,ct),scope.Observed,approved) { }

    public CatalogAttributes(Inventory view,IReadOnlyDictionary<string,QueryFact> measurements,
        Func<SceneTrove.Modules.Library.Contracts.LinkedRoot,SceneTrove.Modules.Library.Contracts.SourceFile,bool> observed,
        string[]? approved)
    {
        current=observed;
        roots=view.Roots.ToDictionary(r=>r.Id);
        facts=measurements;
        var visible=approved?.ToHashSet(StringComparer.Ordinal);
        files=view.Assets.Where(a=>visible==null || visible.Contains(a.PackId))
            .ToDictionary(a=>(a.SourceId,a.File.Key));
        foreach(var item in files.Values)
        {
            if (!facts.TryGetValue(item.Id,out var fact)) continue;
            foreach (var edge in fact.Inputs.Where(x=>x.Available))
            {
                if(edge.Role=="baseColor") colors.Add((item.SourceId,edge.Key));
                else if(edge.Role is not ("image" or "buffer" or "material")) controls.Add((item.SourceId,edge.Key));
            }
        }
    }

    internal static bool AmbiguousChannel(string key)
    {
        var stem=SceneTrove.Modules.Catalog.Domain.CatalogPaths.Stem(key);
        var parts=stem.Split(['.','-','_'],StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length<2)return false;
        // Optional texture orientation qualifier after the channel designation.
        var suffix=parts[^1];
        if(parts.Length>=3 && (suffix.Equals("GL",StringComparison.OrdinalIgnoreCase) ||
            suffix.Equals("DX",StringComparison.OrdinalIgnoreCase)))suffix=parts[^2];
        return ChannelSuffixes.Contains(suffix);
    }

    bool Current(StoredAsset item,Dictionary<string,bool> checkedFiles)
    {
        if(!checkedFiles.TryGetValue(item.Id,out bool valid))
            checkedFiles[item.Id]=valid=current(roots[item.SourceId],item.File);
        return valid;
    }

    ImageSwatch? Pixel(StoredAsset item,Dictionary<string,bool> checkedFiles)
    {
        var key=(item.SourceId,item.File.Key);
        if(!files.ContainsKey(key) || controls.Contains(key) ||
            !colors.Contains(key) && (item.Kind=="mapImage" || AmbiguousChannel(item.File.Key)) ||
            !facts.TryGetValue(item.Id,out var detail) || detail.Swatch is not {} swatch ||
            swatch.Version!="alpha-grid256-rgb4.v1" || swatch.Hex.Length!=7 || !swatch.Hex.StartsWith('#') ||
            !swatch.Hex.Skip(1).All(char.IsAsciiHexDigit) || item.File.Sha256.Length!=64 ||
            !string.Equals(item.File.Sha256,swatch.InputSha256,StringComparison.OrdinalIgnoreCase)) return null;
        return Current(item,checkedFiles)?swatch:null;
    }

    ImageSwatch? Material(StoredAsset item,QueryFact detail,Dictionary<string,bool> checkedFiles)
    {
        var textures=detail.Inputs.Where(d=>d.Role=="baseColor").DistinctBy(d=>d.Key).ToArray();
        if(textures.Length!=1) return null;
        var edge=textures.Single();
        if (!edge.Available || !files.TryGetValue((item.SourceId,edge.Key),out var material) ||
            edge.Bytes!=material.File.Bytes || !string.Equals(edge.Sha256,material.File.Sha256,StringComparison.OrdinalIgnoreCase))
            return null;
        if (edge.OwnerKey is {} owner && owner!=item.File.Key)
        {
            if(!files.TryGetValue((item.SourceId,owner),out var descriptor) || !Current(descriptor,checkedFiles) ||
                !detail.Inputs.Any(d=>d.Key==owner && d.Available && d.Role=="material" &&
                    d.Bytes==descriptor.File.Bytes && string.Equals(d.Sha256,descriptor.File.Sha256,StringComparison.OrdinalIgnoreCase)))
                return null;
        }
        return Current(item,checkedFiles)?Pixel(material,checkedFiles):null;
    }

    public AssetAttributes Get(StoredAsset item,Dictionary<string,bool>? checkedFiles=null,bool colorRequested=true)
    {
        checkedFiles??=[];
        if(!facts.TryGetValue(item.Id,out var fact)) return new(null,null,null,null,null,null,null,null);
        var color=!colorRequested?null:item.Kind switch
        {
            "image" or "mapImage"=>Pixel(item,checkedFiles),
            "model"=>Material(item,fact,checkedFiles),
            _=>null
        };
        var format=fact.Format.Length is >0 and <=16 && fact.Format.All(char.IsAsciiLetterOrDigit)?fact.Format:null;
        return new(format,fact.WidthMm,fact.DepthMm,color?.Family,color?.Hex,color==null?null:
            item.Kind=="model"?"baseColor":"source",color?.Space,color?.Version);
    }

    public static AttributeChoices Options(List<Asset> rows)
    {
        static Dictionary<string,int> Terms(IEnumerable<string?> values)=>values.OfType<string>().GroupBy(v=>v)
            .OrderBy(g=>g.Key,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Count());
        static AttributeRange Dimension(IEnumerable<int?> values)
        {
            int? low=null,high=null;
            int unknown=0;
            foreach(var v in values)
                if(v is {} known) { low=Math.Min(low??known,known); high=Math.Max(high??known,known); }
                else unknown++;
            return new(low,high,unknown);
        }
        return new(Terms(rows.Select(r=>r.Attributes?.Format)),Terms(rows.Select(r=>r.Attributes?.MainColor)),
            Dimension(rows.Select(r=>r.Attributes?.WidthMm)),Dimension(rows.Select(r=>r.HeightMm)),
            Dimension(rows.Select(r=>r.Attributes?.DepthMm)),rows.Count(r=>r.Attributes?.MainColor==null),
            rows.Count(r=>r.Attributes?.Format==null));
    }
}
