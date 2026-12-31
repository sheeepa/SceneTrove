using SceneTrove.Kernel;
namespace SceneTrove.Modules.Selection.Domain;

public static class OrderedMembers
{
    public static AssetReference[] Adjust(AssetReference[] before,(AssetReference Asset,int Position)[] changes,bool add,bool basket)
    {
        if (changes.Length is < 1 or > 512 || changes.Select(c=>c.Asset).Distinct().Count()!=changes.Length ||
            changes.Select(c=>c.Position).Distinct().Count()!=changes.Length) throw new ReadFailure("invalid_input");
        var result=before.ToList();
        foreach (var (item,index) in add ? changes.OrderBy(c=>c.Position) : changes.OrderByDescending(c=>c.Position))
        {
            if (index<0 || index>result.Count) throw new ReadFailure("stale_snapshot");
            if (add)
            {
                if (result.Contains(item)) throw new ReadFailure("stale_snapshot");
                result.Insert(index,item);
            }
            else
            {
                if (index>=result.Count || result[index]!=item) throw new ReadFailure("stale_snapshot");
                result.RemoveAt(index);
            }
        }
        if (basket && result.Count>512) throw new ReadFailure("over_budget");
        return result.ToArray();
    }
}
