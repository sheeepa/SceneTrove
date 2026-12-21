using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    bool pinned=true;
    void ShowInspectorState()
    {
        bool ready=Model.Detail!=null;
        InspectorHeader.Visibility=Visible(ready || Model.Inspecting!=null);
        LoadingDetail.Visibility=Visible(!ready && Model.Inspecting!=null);
        Inspect.Visibility=Visible(ready);
        PrevDetail.IsEnabled=NextDetail.IsEnabled=false;
        int index=Model.IndexOf(Model.Detail?.Item.AssetId);
        if(ready && index>=0 && Model.Page is {} list)
        {
            PrevDetail.IsEnabled=index>0;
            NextDetail.IsEnabled=index<list.Total-1;
            DetailPosition.Text=$"{index+1:N0}  /  {list.Total:N0}";
        }
        else DetailPosition.Text=TextOf("物件详情");
    }
    void ChooseUnit(object sender,RoutedEventArgs e)
    {
        if(Model.Detail?.Item is not {} item || !Model.MaySetUnit)return;
        var menu=new ContextMenu{PlacementTarget=SourceUnit};
        foreach(var unit in new[]{"","mm","cm","m","in","ft"})
        {
            var action=new MenuItem{Header=unit==""?TextOf("单位未知"):unit,
                IsCheckable=true,IsChecked=unit==Model.Package?.Representation?.Unit};
            action.Click+=async(_,_)=>await RunAsync(()=>Model.SetUnitAsync(item,unit));
            menu.Items.Add(action);
        }
        menu.IsOpen=true;
    }
    void UpdateInspector(bool active)
    {
        ShowInspectorState();
        if(Model.Detail is not {} detail)return;
        var asset=detail.Item;
        var tile=new Tile(asset);
        var desk=Model.Desk;
        Facts.Text=tile.Type+(Model.Package is {Representation:not null} data?"   ·   "+Workspace.FormatStatus(data.Status):tile.Selectable?"   ·   "+tile.Role:"");
        ValidateItem.Visibility=Visible(Model.CanUseExtensions);
        RelationsButton.Visibility=Visible(Model.CanLinkItems);
        SourceCreditsButton.Visibility=Visible(Model.CanRegister);
        SourceUnit.Visibility=Visible(Model.MaySetUnit);
        Dimensions.Text=Workspace.DimensionsOf(asset,Model.Package);
        string preview=Workspace.PreviewInfo(detail);
        PreviewEvidence.Text=Model.Package?.Representation==null && asset.Components is int n?preview+Phrase($"\n{n} 个网格组件 · 完整性待验证"):preview;
        PackageEvidence.Text=Model.Package is {} package?PackageSummary(package):"";
        PackageEvidence.Visibility=Visible(PackageEvidence.Text!="");
        var parent=asset.ObjectKey.LastIndexOf('/');
        var source=Model.LabelFor(asset.SourceId);
        DetailSource.Text=source+(parent<0?"":"  ›  "+asset.ObjectKey[..parent].Replace("/","  ›  "));
        AtSource.ToolTip=TextOf("在库内目录定位")+"\n"+DetailSource.Text;
        AtSource.IsEnabled=Model.Local;
        var note=desk?.Corrections.GetValueOrDefault(asset.AssetId,"");
        Annotation.Text=string.IsNullOrWhiteSpace(note)?"":TextOf("人工更正")+"  ·  "+note;
        Annotation.Visibility=Visible(Annotation.Text!="");
        Favorite.Content=desk?.Favorites.Contains(asset.AssetId)==true?TextOf("取消收藏"):TextOf("收藏");
        InBasket.Content=desk?.Basket.Contains(asset.AssetId)==true?TextOf("移出篮子"):TextOf("加入选材篮");
        var allowed=!Model.Local || tile.Selectable;
        Favorite.IsEnabled=EditCorrection.IsEnabled=active;
        InBasket.IsEnabled=active && allowed;
        if(!allowed)InBasket.Content=TextOf("仅工程查看");
        StartCompare.Visibility=PlanItem.Visibility=Visible(allowed);
        StartCompare.IsEnabled=active;
        StartCompare.ToolTip=TextOf("再选一至三件物件进行对比");
        OneItem.Visibility=Visible(Model.Selected.Count>1);
        OneItem.Text=Phrase($"已选 {Model.Selected.Count} 件，右栏操作仅针对当前物件。");
    }
    void PinDetails(object sender,RoutedEventArgs e)
    {
        pinned=!pinned;
        Fit();
        PinInspector.Focus();
    }
    void StepBack(object sender,RoutedEventArgs e)=>Step(-1);
    void StepNext(object sender,RoutedEventArgs e)=>Step(1);
    void ReturnToCard()
    {
        var id=Model.Anchor;
        var view=Model.ViewEpoch;
        Dispatcher.InvokeAsync(()=>{
            if(!IsLoaded || !Model.Online || Model.ViewEpoch!=view || id!=Model.Anchor ||
               Model.Detail!=null || Model.Inspecting!=null || PackRegion.IsVisible)return;
            UpdateLayout();
            Restore();
        },DispatcherPriority.Loaded);
    }
    async void PlanItemClick(object sender,RoutedEventArgs e)
    {
        if(Model.Detail?.Item is {} asset)await OpenComparedAsync([asset.AssetId]);
    }
    void SelectComparison(object sender,RoutedEventArgs e)
    {
        if(Model.Detail?.Item is not {} asset)return;
        if(!Model.Selected.Contains(asset.AssetId))Model.Select(asset.AssetId,true,false);
        Multiple.Active=true;
        Model.CloseDetail();
        Model.Notify(TextOf("点击增减候选，选中两到四件后点下方「对比」。"));
        ReturnToCard();
    }
    async void AtSourceClick(object sender,RoutedEventArgs e)
    {
        if(Model.Detail?.Item is not {} item)return;
        await RunAsync(async ()=>{
            Query.Clear();
            if(!await Model.RevealSourceAsync(item))
            {
                Model.Notify(TextOf("原物件或目录已变化，未定位到相同版本。"));
                return;
            }
            ReturnToCard();
        });
    }
}
