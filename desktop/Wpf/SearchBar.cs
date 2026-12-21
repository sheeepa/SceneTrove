using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    Guid? displayed;
    readonly Dictionary<string,string> omittedNames=[];
    string? namesScope;
    Search? applied;
    bool appliedEnglish;
    string OptionName(string id,int position)
    {
        if(omittedNames.TryGetValue(id,out var name))return name;
        return Phrase($"物件 {position+1}");
    }
    void RememberNames(IEnumerable<string> keys)
    {
        var ids=keys.ToHashSet();
        foreach(var tile in Model.LoadedTiles.Where(t=>ids.Contains(t.Asset.AssetId)))
            omittedNames[tile.Asset.AssetId]=tile.Asset.Name+" · "+tile.Origin;
    }
    void ShowDraft()
    {
        if(!IsInitialized || Conditions==null)return;
        var filter=Model.Filter;
        bool pending=Query.Text.Trim()!=filter.Name && !PackRegion.IsVisible && Model.Online;
        DraftNotice.Visibility=Visible(pending || Model.NeedsPicture);
        DraftNotice.Text=Model.NeedsPicture?TextOf("图片失效，文字已保留"):
            pending && filter.Name.Length>0?Phrase($"仍显示「{filter.Name}」"):
            pending?TextOf("按 Enter 提交"):"";
        DraftNotice.ToolTip=DraftNotice.Text;
        bool visible=filter.HasFilters() || Model.HasPicture || Model.NeedsPicture ||
            filter.Without.Length>0 || filter.SourceIds.Length>0 ||
            (Model.Without.Length>0 && Model.UseSemantic) || pending && (filter.Name.Length>0 || Model.KeptModifier!=null);
        IntentRow.Visibility=Visible(visible && !PackRegion.IsVisible);
    }
    void SyncIntent()
    {
        if(!IsInitialized)return;
        var filter=Model.Filter;
        GoBack.IsEnabled=PackRegion.IsVisible || Model.CanGoBack;
        GoNext.IsEnabled=Model.CanGoForward && (!PackRegion.IsVisible || Model.AtPackList);
        ImageInput.Visibility=Visible(Model.HasPicture && !PackRegion.IsVisible);
        ReferenceButton.Visibility=Visible(Model.Local && !Model.HasPicture);
        if(displayed!=Model.PictureId)
        {
            displayed=Model.PictureId;
            CurrentImage.Source=null;
        }
        if(!Model.Online || Model.Page is {} page && namesScope!=page.ScopeEpoch)
        {
            omittedNames.Clear();
            namesScope=Model.Page?.ScopeEpoch;
        }
        ClearFilters.Visibility=Visible(filter.HasFilters());
        ReselectImage.Visibility=Visible(Model.NeedsPicture);
        string scope=filter.Collection switch
        {
            "basket"=>TextOf("选材篮"),"favorites"=>TextOf("收藏"),
            _ when filter.SourceIds.Length>0=>(filter.Pack?.Name??string.Join(" · ",filter.SourceIds.Select(Model.LabelFor)))+
                (filter.Folder!=null?"  ›  "+filter.Folder.TrimEnd('/').Replace("/","  ›  "):""),
            _=>TextOf("所有来源")
        };
        ScopeTitle.Text=scope;
        ScopeTitle.ToolTip=scope;
        ScopeTitle.Visibility=Visible(filter.Collection==null || filter.HasFilters() || Model.HasPicture);
        ShowDraft();
        if(ReferenceEquals(applied,filter) && appliedEnglish==IsEnglish && appliedAvoid==Model.Without)return;
        applied=filter;
        appliedEnglish=IsEnglish;
        appliedAvoid=Model.Without;
        while(Conditions.Children.Count>3)Conditions.Children.RemoveAt(Conditions.Children.Count-1);
        void Chip(string name,string text,ConditionKind kind,string? id=null)
        {
            var label=new TextBlock{Text=text,MaxWidth=192,TextTrimming=TextTrimming.CharacterEllipsis};
            var content=new DockPanel();
            content.Children.Add(label);
            content.Children.Add(new TextBlock{Text="×",FontSize=16,Margin=new Thickness(8,-1,0,0)});
            var action=Phrase($"移除条件「{text}」");
            var chip=new Button{Name=name,Content=content,ToolTip=action,FontSize=13,Padding=new Thickness(9,3,9,3),
                Margin=new Thickness(0,1,6,3),Background=(Brush)FindResource("Selected"),Foreground=(Brush)FindResource("Accent")};
            AutomationProperties.SetName(chip,action);
            chip.Click+=async (_,_)=>{
                if(!ReferenceEquals(filter,Model.Filter))return;
                await RunAsync(()=>Model.RemoveConditionAsync(kind,id));
                Query.Focus();
                SyncIntent();
            };
            Conditions.Children.Add(chip);
        }
        if(filter.Kind is {} type)Chip("DropKind",Tile.TypeName(type),ConditionKind.Kind);
        if(filter.MaxHeightMm is int mm)
            Chip("DropHeight",TextOf("高度")+" "+(filter.HeightExclusive?"<":"≤")+" "+mm+" mm",ConditionKind.Height);
        if(filter.ExcludeParts)Chip("DropParts",TextOf("排除独立部件"),ConditionKind.Composition);
        if(filter.Without.Length>0)Chip("DropWithout",Phrase($"排除描述 · {filter.Without}"),ConditionKind.Without);
        else if(Model.Without.Length>0 && Model.UseSemantic)
            Chip("DropWithout",Phrase($"下次检索排除 · {Model.Without}"),ConditionKind.Without);
        int position=0;
        foreach(var id in filter.ExcludeIds??[])
            Chip("RestoreItem",Phrase($"排除 · {OptionName(id,position++)}"),ConditionKind.Omitted,id);
    }
    string? appliedAvoid;
    async void ClearFiltersClick(object sender,RoutedEventArgs e)
    {
        await RunAsync(()=>Model.RemoveConditionAsync(ConditionKind.Filters));
        Query.Focus();
    }
    async void RemoveImageClick(object sender,RoutedEventArgs e)
    {
        await RunAsync(RemovePicture);
        Query.Focus();
    }
    void ShowQueryError()
    {
        if(Model.QueryProblem.Length==0)return;
        Empty.Visibility=Visibility.Visible;
        Welcome.Visibility=GoAll.Visibility=EmptyWorkHelp.Visibility=Visibility.Collapsed;
        EmptyReason.Text=Model.QueryProblem;
        RetryQuery.Visibility=Visible(!Model.NeedsPicture);
        SyncIntent();
    }
}
