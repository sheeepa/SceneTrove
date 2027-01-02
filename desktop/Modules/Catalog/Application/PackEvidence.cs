using SceneTrove.Modules.Library.Contracts;
using static SceneTrove.Modules.Catalog.Domain.CatalogPaths;

namespace SceneTrove.Modules.Catalog.Application;

// Infer only boundaries supported by independent files in the same physical tree.
// No file contents, inferred rights, or model inference participate in grouping.
internal sealed class PackEvidence
{
    [Flags]
    enum Role { None=0, Geometry=1, Surface=2 }
    readonly HashSet<string> products=new(StringComparer.Ordinal);
    readonly HashSet<string> formats;
    static Role Section(string folder)=>Leaf(folder).ToLowerInvariant() switch
    {
        "mesh" or "meshes" or "staticmeshes" or "static_meshes" or "models" or "geometry"=>Role.Geometry,
        "materials" or "material" or "textures" or "texture" or "materialinstances"=>Role.Surface,
        _=>Role.None
    };

    static bool Reserved(string folder)=>Section(folder)!=Role.None || Leaf(folder).ToLowerInvariant() is
        "common" or "shared" or "sharedassets" or "commonmaterials" or "developers" or "collections" or
        "maps" or "blueprints" or "characters" or "props" or "engine" or "plugins" or "startercontent";

    public PackEvidence(SourceFile[] files,HashSet<string> containers)
    {
        var sections=new Dictionary<string,Role>(StringComparer.Ordinal);
        var variants=new Dictionary<string,Dictionary<string,HashSet<string>>>(StringComparer.Ordinal);
        var textured=new HashSet<string>(StringComparer.Ordinal);
        foreach(var file in files)
        {
            var key=file.Key;
            var ext=Extension(key);
            if(ext is not ("uasset" or "umap") && !Model(ext) && !Image(ext))continue;
            string? child=null,section=null;
            foreach(var parent in Ancestors(key))
            {
                if(containers.Contains(parent))break;
                if(Leaf(parent).Equals("Content",StringComparison.OrdinalIgnoreCase))
                {
                    if(child!=null && section!=null && !Reserved(child) && ext=="uasset")
                        sections[child]=sections.GetValueOrDefault(child)|Section(section);
                    break;
                }
                if(child!=null && parent.Length>0)
                {
                    var branch=Leaf(child).ToLowerInvariant();
                    if(Image(ext) && branch is "textures" or "texture")textured.Add(parent);
                    if(Model(ext) && branch==ext)
                    {
                        if(!variants.TryGetValue(parent,out var sets))variants[parent]=sets=new();
                        if(!sets.TryGetValue(ext,out var stems))sets[ext]=stems=new(StringComparer.OrdinalIgnoreCase);
                        stems.Add(Stem(key));
                    }
                }
                section=child;
                child=parent;
            }
        }
        // One coherent subtree could be an ordinary part of a single project.
        foreach(var peers in sections.Where(p=>p.Value==(Role.Geometry|Role.Surface))
            .Select(p=>p.Key).GroupBy(Folder,StringComparer.Ordinal))
            if(peers.Count()>=2)products.UnionWith(peers);
        formats=new(StringComparer.Ordinal);
        foreach(var (path,sets) in variants)
        {
            if(sets.Count<2 || !textured.Contains(path))continue;
            var reference=sets.Values.First();
            if(sets.Values.All(reference.SetEquals))formats.Add(path);
        }
    }

    public string? Select(string[] folders,string? container,string? content)
    {
        for(int i=0;i<folders.Length;i++)
        {
            var folder=folders[i];
            if(folder==container || folder==content)break;
            if(products.Contains(folder))return folder;
            if(i>0 && container==null && content==null && formats.Contains(folder))
            {
                string branch=Leaf(folders[i-1]).ToLowerInvariant();
                if(Model(branch) || branch is "textures" or "texture")return folder;
            }
        }
        return null;
    }

    public string Reason(string path)=>products.Contains(path)?"ue_sections":formats.Contains(path)?"model_variants":"folder";
}
