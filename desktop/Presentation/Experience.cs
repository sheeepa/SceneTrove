using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Branch(string name,string source,string? path,int count,bool children,long generation) : ObservableObject
{
    [ObservableProperty] public partial bool Expanded {get;set;}
    [ObservableProperty] public partial bool Current {get;internal set;}
    public string Name { get; }=name;
    public string Display => $"{Name}  ·  {Count}";
    public string SourceId { get; }=source;
    public string? Folder { get; }=path;
    public int Count { get; }=count;
    internal long Generation { get; }=generation;
    internal bool Loaded { get; set; }=!children;
    public ObservableCollection<Branch> Children { get; }=children ? [new(TextOf("载入中…"),source,null,0,false,-1)] : [];
}
public sealed class Decision(Tile? tile, Choice entry) : ObservableObject
{
    readonly string? revision=tile?.Asset.Rev;
    public Tile? Tile {get;private set;}=tile;
    public void BindVerified(Tile? tile,Choice? saved=null)
    {
        // Reconnecting a source increments the visible asset revision even for identical bytes.
        // A saved entry is projected only while its original evidence still matches.
        bool sameEvidence=saved!=null && saved.EntryId==Entry.EntryId && saved.AssetId==Entry.AssetId;
        Tile=(sameEvidence || tile?.Asset.Rev==revision) && tile?.Asset.AssetId==Entry.AssetId?tile:null;
        OnPropertyChanged(nameof(Tile));OnPropertyChanged(nameof(Name));
    }
    public Choice Entry { get; } = entry;
    public string Name => Tile?.Asset.Name ?? TextOf("原物件不可用");
    public bool Chosen { get; set; } = entry.Chosen;
    public string Note { get; set; } = entry.Note;
    public Choice Save() => Entry with {Chosen=Chosen,Note=Note};
}
public sealed partial class Workspace
{
    public const string Prompt = "黑色老式路灯，高度不超过 3 米，不要单独灯头";
    public const string RainId = "night-stop";
    public static string SourceName(string source) => source switch
    {
        "old" => TextOf("旧城"), "transit" => TextOf("交通设施"), _ => source
    };
    public static readonly string[] Lamps = ["a","b","c"];
    public Scene Example() => Desk!.Scenes.FirstOrDefault(s=>s.SceneId==RainId)
        ?? new Scene(RainId,TextOf("雨夜公交站"),TextOf("净高限制 3 米。座椅暂不带入，保留备用灯。"),"0",
        [new("ea","a",true,TextOf("照明 · 首选")),new("eb","b",false,TextOf("照明 · 备选")),new("ed","d",true,TextOf("雨棚 · 组合蓝图"))]);

    [ObservableProperty] public partial Branch[] Folders { get; private set; } = [];
    long treeGeneration;
    [ObservableProperty] public partial bool ProjectView { get; private set; }
    Branch[] Nodes(DirectoryPage page,long generation) => page.Nodes.Select(n=>
        new Branch(n.Folder==null?LabelFor(n.SourceId):n.Name,n.SourceId,n.Folder,n.Count,n.Children,generation)
              {Current=Filter.SourceIds.Length==1 && Filter.SourceIds[0]==n.SourceId && n.Folder==Filter.Folder})
        .OrderBy(b=>b.Name,StringComparer.CurrentCultureIgnoreCase).ToArray();

    public async Task LoadTreeAsync()
    {
        if(client is not IDirectories reader || !Online || Page==null)return;
        var generation=++treeGeneration;
        var session=sessionEpoch;
        var level=Filter.Pack is {} pack
            ?await Packs.PackFoldersAsync(pack,null,null,Local && !ProjectView,lifetime.Token)
            :await reader.FoldersAsync(null,null,Local && !ProjectView,lifetime.Token);
        if (generation==treeGeneration && session==sessionEpoch && level.ScopeEpoch==Page?.ScopeEpoch &&
            level.CatalogRev==Page.CatalogRev) Folders=Nodes(level,generation);
    }
    public async Task ExpandAsync(Branch branch)
    {
        if(branch.Generation!=treeGeneration || branch.Loaded || client is not IDirectories reader || !Online)return;
        var session=sessionEpoch;
        var level=Filter.Pack is {} pack
            ?await Packs.PackFoldersAsync(pack,branch.SourceId,branch.Folder,Local && !ProjectView,lifetime.Token)
            :await reader.FoldersAsync(branch.SourceId,branch.Folder,Local && !ProjectView,lifetime.Token);
        if(session!=sessionEpoch || branch.Generation!=treeGeneration || branch.Loaded || !Online)return;
        if(Page?.ScopeEpoch!=level.ScopeEpoch || Page.CatalogRev!=level.CatalogRev)
        {
            Notify(TextOf("目录已变化，请刷新再展开。")); PendingRefresh=true; return;
        }
        if(branch.Loaded)return;
        branch.Loaded=true;
        foreach(var node in Nodes(level,treeGeneration)) branch.Children.Add(node);
        branch.Children.RemoveAt(0);
    }
    public async Task ToggleProjectAsync()
    {
        if(!Local)return;
        await SearchAsync(new("",Filter.SourceIds,Folder:Filter.Folder,Pack:Filter.Pack),project:!ProjectView);
        await LoadTreeAsync();
    }
    public Task<WorkList> JobsAsync() => ((IReview)client).JobsAsync(lifetime.Token);
    public async Task<Estimate> ReviewAsync(Scene scene)
    {
        var plan = await ((IReview)client).ReviewAsync(scene.SceneId,scene.Revision,lifetime.Token);
        if (!Online || plan.SceneId!=scene.SceneId || plan.Revision!=scene.Revision ||
            Desk?.Scenes.SingleOrDefault(s=>s.SceneId==scene.SceneId)?.Revision!=scene.Revision)
            throw new CoreError("RevisionConflict",TextOf("方案已更新，请重新预查。"));
        return plan;
    }
    public async Task<Tile?> ResolveAsync(string? id)
    {
        var instance=Page?.InstanceId;
        if (id==null || instance==null) return null;
        var scope=Page!.ScopeEpoch;
        try
        {
            var value=await AssetDetailAsync(id,lifetime.Token);
            if(value.InstanceId!=instance || Page?.InstanceId!=instance || Page.ScopeEpoch!=scope ||
               value.Item.AssetId!=id)return null;
            return Card(value.Item);
        }
        catch (CoreError e) when(e.Code=="NotVisible") { return null; }
    }
    public async Task<ObservableCollection<Decision>> DecisionsAsync(Scene scene)
    {
        var result = new ObservableCollection<Decision>();
        foreach(var entry in scene.Entries) result.Add(new(await ResolveAsync(entry.AssetId),entry));
        return result;
    }
    public Scene FromIds(IEnumerable<string> ids)
    {
        var key = Guid.NewGuid().ToString("N");
        return new(key,TextOf("新场景方案"),"","0",ids.Distinct().Select((id,i)=>
            new Choice(key+"-"+i,id,true,"")).ToArray());
    }
}
