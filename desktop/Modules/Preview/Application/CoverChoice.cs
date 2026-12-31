using SceneTrove.Modules.Catalog.Contracts;
namespace SceneTrove.Modules.Preview.Application;

public static class CoverChoice
{
    public static (string Origin, string[] Digests) Pick(ManagedPack pack, IEnumerable<StoredAsset> inventory)
    {
        var visible=inventory.Where(x=>x.PackId==pack.Id && x.Thumbnail!=null)
            .OrderBy(x=>x.File.Key,StringComparer.OrdinalIgnoreCase).ToArray();
        var pin=visible.FirstOrDefault(a=>a.Id==pack.Pinned);
        if (pin!=null) return ("manual",[pin.Thumbnail!]);
        var showcase=visible.FirstOrDefault(a=>a.Kind=="image" && a.File.Key.Split('/').Any(k=>
            k.Equals("Showcase",StringComparison.OrdinalIgnoreCase) || k.StartsWith("Showcase.",StringComparison.OrdinalIgnoreCase)));
        if (showcase!=null) return ("showcase",[showcase.Thumbnail!]);
        var original=visible.FirstOrDefault(a=>a.Kind=="image" && a.Entry);
        if (original!=null) return ("original",[original.Thumbnail!]);
        return ("generated",visible.Where(a=>a.Entry).Select(a=>a.Thumbnail!).Distinct().Take(3).ToArray());
    }
}
