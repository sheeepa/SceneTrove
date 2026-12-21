using System.Windows;
using System.Windows.Controls;
using Shijing.Contracts;
namespace Shijing.Wpf;

public partial class SceneEditor
{
    EditorPair? pair;
    async void PairTarget(object sender,RoutedEventArgs e)=>await Execute(async ()=>{
        if(SelectedTarget is not {} t)return;
        var previous=pair;
        pair=null;
        try{
            var actual=await model.PairEditorAsync(t,previous);
            if(!IsLoaded || SelectedTarget!=t)return;
            pair=actual;
            TargetState.Text=Phrase($"已配对 UE 编辑器 {actual.Pid}，仅可观察。关闭编辑器后请重新预查。");
            if(t.Rehearsal || Dirty || Stale || model.PendingRefresh || !current.Entries.Any(x=>x.Chosen))return;
            var observed=await model.ReadEditorAsync(current,actual);
            if(!IsLoaded || SelectedTarget!=t || Dirty || Stale || model.PendingRefresh)return;
            var risks=observed.Dirty.Concat(observed.NewlyLoaded).Concat(observed.Conflicts).Distinct().ToArray();
            TargetState.Text=Phrase($"UE {actual.Pid}  ·  已载入 {observed.Loaded}/{observed.Count} 包  ·  未保存 {observed.Dirty.Length}  ·  待新增但已载入 {observed.NewlyLoaded.Length}  ·  冲突 {observed.Conflicts.Length}\n")+
                (risks.Length>0?string.Join("\n",risks.Take(3))+"\n":"")+
                TextOf("无法保证编辑器内独占操作。请自行核对未保存内容，关闭编辑器，刷新目标并重新预查。");
        }catch(CoreError){
            TargetState.Text=pair==null?TextOf("未能连接本次受限 Bridge。请核对项目和插件。不会连接其他打开的工程。"):
                TextOf("状态核对未完成。请关闭编辑器，刷新目标并重新预查。");
            pair=null;
        }
    });
    IsolatedTarget? SelectedTarget=>TargetList.SelectedItem as IsolatedTarget;
    void ShowTargets()
    {
        TargetGroup.Visibility=model.CanUseTargets?Visibility.Visible:Visibility.Collapsed;
        ConnectEditor.Visibility=model.CanVerify && SelectedTarget?.State=="editor"?Visibility.Visible:Visibility.Collapsed;
        ConnectEditor.Content=pair==null?TextOf("配对受限编辑器"):TextOf("核对编辑器");
        TargetGroup.IsEnabled=!busy && !Stale;
        CheckIsolated.IsEnabled=ReviewTarget.IsEnabled && SelectedTarget?.State=="closed";
    }
    async void LoadTargets(object sender,RoutedEventArgs e)
    {
        if(model.CanUseTargets)await ReadTargets(false);
    }
    async void CreateTarget(object sender,RoutedEventArgs e)=>await ReadTargets(true);
    Task ReadTargets(bool create)=>Execute(async ()=>{
        var previous=SelectedTarget?.TargetId;
        var (items,created)=await model.TargetsAsync(create);
        if(!IsLoaded)return;
        TargetList.ItemsSource=items;
        TargetList.SelectedItem=items.SingleOrDefault(x=>x.TargetId==(created??previous))??items.FirstOrDefault();
        if(items.Length==0)TargetState.Text=TextOf("尚无目标。新建只会在本版资料旁创建空白 UE 工程。");
    });
    void ChangeTarget(object sender,SelectionChangedEventArgs e)
    {
        pair=null;
        if(SelectedTarget is not {} t)return;
        TargetState.Text=t.Reason+(t.State=="editor" && !model.CanVerify?
            TextOf(" 当前资料位置未配备受限编辑器。请在关闭编辑器后刷新目标。"):"");
        TargetPath.Text=t.Descriptor??TextOf("未能确认原路径");
        TargetPath.ToolTip=t.Identity;
        ClearStatic();
        ShowTargets();
    }
    async void InspectTarget(object sender,RoutedEventArgs e)
    {
        if(SelectedTarget is {State:"closed"} target)await ReviewIsolated(target);
    }
}
