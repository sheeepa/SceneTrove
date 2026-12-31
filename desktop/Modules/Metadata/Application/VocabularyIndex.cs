using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.Modules.Metadata.Domain.MetadataValues;

namespace SceneTrove.Modules.Metadata.Application;

// A library label can annotate an already visible tag. It cannot create a grant, a tag or a new member.
public sealed class VocabularyIndex
{
    readonly Dictionary<string,VocabularyTerm> current=new(Names);
    readonly Dictionary<string,VocabularyTerm> previous=new(Names);
    readonly Dictionary<string,string> aliases=new(Names);
    static string Key(bool category,string path)=>(category?"C:":"T:")+path;
    static readonly string[] Defaults=["建筑","家具","自然","角色","交通工具","武器装备","机械工业","生活道具","科幻设施","其他"];
    public static VocabularyTerm[] Initial=>Defaults.Select(p=>new VocabularyTerm(p,true,null,[],[])).ToArray();
    public static VocabularyTerm[] Active(VocabularyBook book)=>book.Version==0?Initial:book.Current;
    public static VocabularyTerm Empty(bool category,string name)=>new(name,category,null,[],[]);
    public static bool Under(string path,string root)=>Names.Equals(path,root) ||
        path.StartsWith(root+"/",StringComparison.OrdinalIgnoreCase);

    public static IEnumerable<string> Parents(string path)
    {
        for(int i=path.IndexOf('/');i>=0;i=path.IndexOf('/',i+1))
            if(i!=0)yield return path[..i];
        yield return path;
    }

    public static VocabularyTerm Normalize(VocabularyTerm term)
    {
        Size(term.Aliases,32);
        Size(term.Previous,128);
        var path=Tag(term.Path);
        var entries=term.Aliases.Select(Tag).ToArray();
        var prior=term.Previous.Select(Tag).ToArray();
        if(term.Category)Require(path.Length<=128 && term.Color==null && entries.Length==0);
        Unique(entries,"alias_conflict");
        Unique(prior,"alias_conflict");
        return new(path,term.Category,Color(term.Color),entries,prior);
    }

    public VocabularyIndex(VocabularyTerm[] terms)
    {
        Size(terms,2048);
        foreach(var input in terms)
        {
            var term=Normalize(input);
            Require(current.TryAdd(Key(term.Category,term.Path),term),"alias_conflict");
            foreach(var old in term.Previous)
                Require(previous.TryAdd(Key(term.Category,old),term),"alias_conflict");
            foreach(var alias in term.Aliases)
                Require(aliases.TryAdd(alias,term.Path),"alias_conflict");
        }
        foreach(var t in current.Values)
        {
            Require(Resolve(t.Category,t.Path)==t.Path,"alias_conflict");
            CheckPath(t.Category,t.Path);
            foreach(var path in t.Previous)CheckPath(t.Category,path);
        }
    }

    public void CheckPath(bool category,string path)
    {
        if(!category)Require(!Parents(path).Any(aliases.ContainsKey),"alias_conflict");
    }

    public void CheckPersonal(AliasEntry link)
    {
        if(aliases.TryGetValue(link.Alias,out var meaning))
            Require(Names.Equals(meaning,Resolve(false,link.Tag)),"alias_conflict");
        Require(!current.ContainsKey(Key(false,link.Alias)) && !previous.ContainsKey(Key(false,link.Alias)),
            "alias_conflict");
    }

    public string Resolve(bool category,string path)
    {
        string candidate=path;
        while(true)
        {
            if(previous.TryGetValue(Key(category,candidate),out var rule))return rule.Path+path[candidate.Length..];
            int slash=candidate.LastIndexOf('/');
            if(slash<0)break;
            candidate=candidate[..slash];
        }
        return current.TryGetValue(Key(category,path),out var hit)?hit.Path:path;
    }

    public string[] Aliases(string path)=>current.TryGetValue(Key(false,path),out var item)?item.Aliases:[];
    public string[] Tags(IEnumerable<string> tags)=>tags.Select(t=>Resolve(false,t)).Distinct(Names).ToArray();

    public MetadataEntry Effective(MetadataEntry row)
    {
        var tags=Tags(row.Tags);
        var linked=row.Aliases.Select(a=>a with {Tag=Resolve(false,a.Tag)})
            .Concat(tags.SelectMany(t=>Aliases(t).Select(a=>new AliasEntry(t,a)))).DistinctBy(a=>a.Alias,Names);
        return row with {Tags=tags,Aliases=linked.ToArray(),
            Category=row.Category==null?null:Resolve(true,row.Category)};
    }

    public static VocabularyTerm[] Change(VocabularyTerm[] terms,VocabularyTerm[] visible,VocabularyTerm incoming,
        string action,string? destination)
    {
        var term=Normalize(incoming);
        bool Same(VocabularyTerm t)=>t.Category==term.Category;
        var list=terms.ToList();
        if(action=="set")
        {
            var old=list.FirstOrDefault(t=>Same(t) && Names.Equals(t.Path,term.Path));
            if(old!=null)list.Remove(old);
            list.Insert(0,term with {Previous=old?.Previous??[]});
            return list.ToArray();
        }
        Require(action is "move" or "merge");
        string target=Tag(destination);
        Require(!Under(target,term.Path));
        var branch=visible.Where(t=>Same(t) && Under(t.Path,term.Path)).ToArray();
        Require(branch.Length!=0,"not_available");
        bool exists=visible.Any(t=>Same(t) && Names.Equals(t.Path,target));
        Require(exists==(action=="merge"),"invalid_destination");
        list.RemoveAll(t=>Same(t) && Under(t.Path,term.Path));
        foreach(var prior in branch)
        {
            string path=target+prior.Path[term.Path.Length..];
            var other=list.FirstOrDefault(t=>Same(t) && Names.Equals(t.Path,path));
            if(other!=null)
            {
                Require(action=="merge","invalid_destination");
                if(prior.Color!=null && other.Color!=null && prior.Color!=other.Color)
                    throw new ReadFailure("color_conflict");
                list.Remove(other);
            }
            var linked=prior.Aliases.Concat(other?.Aliases??[]).Distinct(Names).ToArray();
            var former=prior.Previous.Concat(other?.Previous??[]).Append(prior.Path)
                .Distinct(Names).Where(p=>!Names.Equals(p,path)).ToArray();
            list.Insert(0,Normalize(new(path,term.Category,prior.Color??other?.Color,linked,former)));
        }
        return list.ToArray();
    }
}
