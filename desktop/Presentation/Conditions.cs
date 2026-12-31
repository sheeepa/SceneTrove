using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public enum ConditionKind { Source, Kind, Height, Composition, Omitted, Without, Filters }

public static class SearchConditions
{
    public static bool HasFilters(this Search filter)=>filter.Kind!=null || filter.MaxHeightMm!=null ||
        filter.ExcludeParts || filter.ExcludeIds is {Length:>0};

    public static Search WithoutCondition(this Search filter,ConditionKind kind,string? key=null)=>kind switch
    {
        ConditionKind.Source=>filter with {Pack=null,SourceIds=[],Folder=null,Ids=null,Collection=null},
        ConditionKind.Kind=>filter with {Kind=null},
        ConditionKind.Height=>filter with {MaxHeightMm=null,HeightExclusive=false},
        ConditionKind.Composition=>filter with {ExcludeParts=false},
        ConditionKind.Without=>filter with {Without=""},
        ConditionKind.Omitted when key!=null=>filter with {ExcludeIds=Others(filter.ExcludeIds,key)},
        ConditionKind.Filters=>filter with
        {
            Kind=null,MaxHeightMm=null,HeightExclusive=false,ExcludeParts=false,ExcludeIds=null
        },
        _=>throw new ArgumentException(nameof(kind))
    };
    static string[]? Others(string[]? ids,string key)
    {
        var left=(ids??[]).Where(x=>x!=key).ToArray();
        return left.Length==0?null:left;
    }
}

public sealed partial class Workspace
{
    public async Task ChangeConditionsAsync(Search next)
    {
        if(!Online || next.Reference!=Filter.Reference)return;
        var prior=Filter;
        var page=Page?.ListId;
        if(HasPicture)await RefilterPictureAsync(next);
        else await SearchAsync(next,keepDraft:KeptModifier!=null);
        if(!NeedsPicture && (prior.Kind!=next.Kind || prior.MaxHeightMm!=next.MaxHeightMm || prior.HeightExclusive!=next.HeightExclusive ||
           prior.ExcludeParts!=next.ExcludeParts || prior.Without!=next.Without || !(prior.ExcludeIds??[]).SequenceEqual(next.ExcludeIds??[])))RememberConditions(page);
    }
    public async Task RemoveConditionAsync(ConditionKind kind,string? key=null)
    {
        var next=Filter.WithoutCondition(kind,key);
        if(kind==ConditionKind.Without)SearchMode(UseSemantic,MatchMode);
        await ChangeConditionsAsync(next);
    }
}
