namespace SceneTrove.Modules.Catalog.Domain;

public static class CatalogPaths
{
    public static string Extension(string key) => key.LastIndexOf('.') is var n && n > key.LastIndexOf('/') ?
        key[(n+1)..].ToLowerInvariant() : "";
    public static string Folder(string key) => key.LastIndexOf('/') is var n && n>=0 ? key[..n] : "";
    public static string Leaf(string key) => key[(key.LastIndexOf('/')+1)..];
    public static string Stem(string key) => Leaf(key).LastIndexOf('.') is var n && n>0 ? Leaf(key)[..n] : Leaf(key);
    public static bool Within(string path,string key) => path.Length==0 || path==key || key.StartsWith(path+"/",StringComparison.Ordinal);
    public static bool Model(string ext) => ext is "gltf" or "glb" or "fbx" or "obj";
    public static bool Image(string ext) => ext is "png" or "jpg" or "jpeg" or "tga" or "hdr" or "exr";
    public static bool Known(string key)
    {
        var ext=Extension(key);
        return Model(ext) || Image(ext) || ext is "uasset" or "umap" or "uexp" or "ubulk" or "uptnl" or
            "mtl" or "bin" or "uproject" or "uplugin";
    }
    public static bool Selectable(string kind) => kind is "image" or "model" or "blueprint" or "staticMesh";
    public static string InitialKind(string key)
    {
        string ext=Extension(key);
        if (Model(ext)) return "model";
        if (Image(ext)) return "image";
        return ext switch
        {
            "uasset" => "unverified", "umap" => "map", "mtl" => "material", _ => "other"
        };
    }

    public static IEnumerable<string> Ancestors(string key)
    {
        string folder=Folder(key);
        while(true)
        {
            yield return folder;
            if(folder.Length==0) yield break;
            folder=Folder(folder);
        }
    }
}
