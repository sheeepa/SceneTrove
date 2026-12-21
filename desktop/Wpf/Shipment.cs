using System.Windows;
using Shijing.Contracts;

namespace Shijing.Wpf;

public partial class SceneEditor
{
    Rehearsal? testHost;
    async void PrepareLoad(object sender,RoutedEventArgs e)=>await Execute(async ()=>{
        if(Dirty||Stale||CurrentPlan is not {} plan||Trusted.IsChecked!=true){
            LoadInfo.Text=TextOf("请核对来源和清单，并明确同意验证副本。");return;
        }
        testHost=await model.PrepareLoadAsync(plan);
        StageLoad.IsEnabled=false;
        ReadLoad.IsEnabled=true;
        LoadInfo.Text=Phrase($"已创建独立验证副本 {testHost.TargetId}。请在隔离控制器启动后核验。没有向目标工程写入。");
    });
    async void CheckLoad(object sender,RoutedEventArgs e)=>await Execute(async ()=>{
        if(Dirty||Stale||testHost==null||CurrentPlan?.Seal!=testHost.Seal)return;
        var result=await model.CheckLoadAsync(testHost);
        LoadInfo.Text=Phrase($"引擎已核对 {result.Count} 个包，{result.Slots} 个槽位，{result.Blueprints} 个蓝图，{result.SkeletonLinks} 处骨架引用。")+
            (result.Blueprints>0?Phrase($"组件 {result.Components} 个，包含 {result.GraphTemplates} 个图表组件模板。网格模板已绑定 {result.BoundMeshes}/{result.MeshComponents}。脚本函数 {result.ScriptFunctions} 个，{result.CompileWarnings} 个蓝图带编译警告。未运行脚本。"):"")+
            TextOf("退出隔离编辑器后，请再次预查原目标。");
        ReadLoad.IsEnabled=false;
    });
    static string VerifiedNotes(ImportPlan p)
    {
        if(p.LoadProof==null)return "";
        var warnings=p.CompileWarnings==0?"":Phrase($"{p.CompileWarnings} 个蓝图有编译警告。");
        var dynamic=p.DynamicEntries==0?"":Phrase($"{p.DynamicEntries} 个确定项依赖动态组件，默认绑定不足以证明最终外观。");
        return warnings+dynamic+TextOf("已核对隔离加载，未验证运行时逻辑、渲染或打包。\n");
    }
    public ImportPlan? CurrentPlan {get;private set;}
    Task ReviewIsolated(IsolatedTarget target)=>Execute(async ()=>{
        ClearStatic();
        if(Dirty || Stale || model.PendingRefresh || target.Descriptor==null)return;
        Feedback.Text=TextOf("正在逐包核对确定项、依赖和目标文件…");
        var draft=await model.PlanImportAsync(current,target);
        if(Dirty||Stale||model.PendingRefresh||!IsLoaded||target!=SelectedTarget)return;
        CurrentPlan=draft;
        var label=draft.Status switch{"ready"=>TextOf("可进入确认"),"needsValidation"=>TextOf("仍需核验"),"blocked"=>TextOf("导入已阻止"),_=>TextOf("状态未知")};
        LastReview=new ProjectReview(current.SceneId,current.Revision,true,draft.Approved,target.Name!,target.Engine!,
            target.Hash!,target.Content!,target.Plugins!.Select(x=>new ProjectPlugin(x.Key,x.Value)).ToArray(),
            target.Modules!,draft.Status,label,[..draft.Issues,..draft.Needs],draft.Ledger);
        reviewScope=draft.Scope;
        reviewCatalog=draft.Catalog;
        ReviewKind.Text=TextOf("隔离目标  ·  尚未写入");
        ProjectTitle.Text=Phrase($"导入清单   ·   {target.TargetId}");
        ProjectTitle.ToolTip=target.Descriptor;
        ProjectSummary.Text=Phrase($"{label}   ·   {draft.Approved.Length} 个确定项");
        Breakdown.Text=draft.Status=="blocked"
            ? Phrase($"涉及 {draft.Ledger.Length} 个包   ·   {draft.Issues.Length} 项阻断\n请核对下方原因或换一个空白目标。当前没有写入文件。")
            : Phrase($"新增 {draft.Additions} 包 / {draft.Files} 文件   ·   复用 {draft.Reused} 包\n")+
            Phrase($"新增 {ulong.Parse(draft.Bytes):N0} 字节   ·   共享 {ulong.Parse(draft.Shared):N0} 字节   ·   预留 {ulong.Parse(draft.Peak):N0} 字节");
        ProjectNotes.Text=string.Join("\n",LastReview.Notes);
        if(draft.Runtime!=null)
            ProjectNotes.Text=Phrase($"已核对 UE 5.9.0  ·  构建 61469031   ·   {draft.EngineFiles} 份引擎资源\n模块  {string.Join("、",draft.Modules??[])}\n")+ProjectNotes.Text;
        if(draft.LoadProof!=null)ProjectNotes.Text=VerifiedNotes(draft)+ProjectNotes.Text;
        DescriptorInfo.Text=Phrase($"{target.Descriptor}\n工程身份  {target.Identity}\nContent  {target.Content}\n工程描述  {target.Hash}\n本次计划  {draft.Seal}");
        if(draft.Status=="needsValidation"){
            LoadPanel.Visibility=Visibility.Visible;
            Trusted.Visibility=model.CanVerify?Visibility.Visible:Visibility.Collapsed;
            StageLoad.IsEnabled=model.CanVerify;
            ReadLoad.IsEnabled=false;
            LoadInfo.Text=model.CanVerify?TextOf("仅在受控验证工程核对加载情况，凭据限本次任务。"):TextOf("本机候选未连接隔离验证宿主，此清单暂时不能提交。");
        }
        CommitCard.Visibility=model.CanImport && draft.Status=="ready" && draft.Files>0 ? Visibility.Visible:Visibility.Collapsed;
        if(draft.Status=="ready" && draft.Files==0) ProjectSummary.Text=TextOf("目标已有全部内容，无需重复导入");
        FilterEvidence(this,new RoutedEventArgs());
        StaticReport.Visibility=Visibility.Visible;
        Feedback.Text=Phrase($"第 {current.Revision} 版确定项。请核对来源、目标与逐包清单。");
        EditorScroll.UpdateLayout();
        EditorScroll.ScrollToEnd();
    });
    async void BackToAsset(object sender,RoutedEventArgs e)
    {
        if(CurrentPlan==null || Dirty || Stale || PackageList.SelectedIndex<0 ||
            PackageList.SelectedIndex>=visibleFacts.Length)return;
        var item=visibleFacts[PackageList.SelectedIndex];
        if(item.Roots is not {Length:>0} ids)return;
        Window.GetWindow(this)?.Close();
        try{
            await model.SearchAsync(new("",[],Ids:ids),project:current.ProjectFile || model.ProjectView);
            if(model.Page?.Total>0)await model.ShowAsync(model.Tiles[0].Asset.AssetId);
        }catch(Exception){model.Notify(TextOf("无法显示入口物件，请刷新资料库。"));}
    }
}
