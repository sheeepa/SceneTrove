using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Application;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.StudioHost;

internal sealed class VocabularyViews
{
    readonly Dictionary<string,VocabularyTerm> terms=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,int> counts=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<AssetReference,string[]> members=[];
    readonly VocabularyIndex index;
    static string Key(bool category,string path)=>(category?"C:":"T:")+path;

    public VocabularyViews(VocabularyTerm[] definitions,Inventory view,ProductState products,MetadataBook book,CancellationToken ct)
    {
        index=new VocabularyIndex(definitions);
        var allowed=view.Packs.Where(p=>!p.Hidden && !p.Paused).Select(p=>p.Id).ToHashSet();
        var common=new PrimaryMembership(products,view,allowed);
        var items=book.Rows.ToDictionary(x=>x.Asset);
        foreach(var term in definitions)terms.Add(Key(term.Category,term.Path),term);
        foreach(var term in definitions)Include(term.Category,term.Path,null);
        foreach(var asset in view.Assets)
        {
            ct.ThrowIfCancellationRequested();
            if(!asset.Entry || !allowed.Contains(asset.PackId))continue;
            var key=asset.Reference(view.Stamp.LibraryId);
            var own=items.GetValueOrDefault(key);
            var effective=common.Resolve(asset,own?.Tags??[],own?.Description,own?.Manual.Contains("description")==true);
            var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var path in index.Tags(effective.Tags))Include(false,path,keys);
            if(own?.Category is {} category)Include(true,index.Resolve(true,category),keys);
            if(keys.Count==0)continue;
            foreach(var k in keys)counts[k]=counts.GetValueOrDefault(k)+1;
            members.Add(key,keys.ToArray());
        }
    }

    void Include(bool category,string path,HashSet<string>? keys)
    {
        foreach(var name in VocabularyIndex.Parents(path))
        {
            var key=Key(category,name);
            terms.TryAdd(key,VocabularyIndex.Empty(category,name));
            keys?.Add(key);
        }
    }

    public void CheckLinks(MetadataBook book,ProductState packs)
    {
        foreach(var tag in packs.Products.SelectMany(t=>t.Tags))index.CheckPath(false,tag);
        foreach(var row in book.Rows)
        {
            foreach(var tag in row.Tags)index.CheckPath(false,tag);
            foreach(var alias in row.Aliases)
            {
                index.CheckPersonal(alias);
                if(terms.ContainsKey(Key(false,alias.Alias)))throw new ReadFailure("alias_conflict");
            }
        }
    }

    public VocabularyTerm[] All=>terms.Values.ToArray();
    VocabularyItem? Item(string key)=>terms.TryGetValue(key,out var t)?
        new(t.Path,t.Category,t.Color,[..t.Aliases],[..t.Previous],counts.GetValueOrDefault(key)):null;
    public VocabularyItem[] Items()=>terms.Keys.Select(key=>Item(key)!).ToArray();

    public (int Affected,VocabularyDelta[] Changes) Compare(VocabularyViews after)
    {
        var changed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changes=new List<VocabularyDelta>();
        foreach(var key in terms.Keys.Union(after.terms.Keys,StringComparer.OrdinalIgnoreCase))
        {
            var first=Item(key);
            var second=after.Item(key);
            if(first!=null && second!=null && first.Path==second.Path && first.Count==second.Count &&
                first.Color==second.Color && first.Aliases.SequenceEqual(second.Aliases) &&
                first.Previous.SequenceEqual(second.Previous))continue;
            changed.Add(key);
            changes.Add(new(first,second));
        }
        int affected=members.Keys.Union(after.members.Keys).Count(k=>
            members.TryGetValue(k,out var a) && a.Any(changed.Contains) ||
            after.members.TryGetValue(k,out var b) && b.Any(changed.Contains));
        return (affected,changes.ToArray());
    }
}
