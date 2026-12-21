using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class SceneEditor
{
    string? reviewScope,reviewCatalog,reviewedDescriptor;
    public ProjectReview? LastReview{get;private set;}
    void ClearStatic()
    {
        ForgetAction();
        CurrentPlan=null;
        testHost=null;
        LoadPanel.Visibility=Visibility.Collapsed;
        Trusted.IsChecked=false;
        LoadInfo.Text="";
        ReviewKind.Text=TextOf("仅静态检查   ·   工程零写入");
        EntryAssets.Visibility=Visibility.Collapsed;
        LastReview=null;reviewScope=reviewCatalog=null;visibleFacts=[];
        reviewedDescriptor=null;
        ExportLocation.Clear();
        ReportExport.Visibility=ExportLocation.Visibility=Visibility.Collapsed;
        StaticReport.Visibility=Visibility.Collapsed;
        FindPackage.Clear();WarningsOnly.IsChecked=false;
        PackageList.ItemsSource=null;
        ProjectTitle.Text=ProjectSummary.Text=Breakdown.Text=DescriptorInfo.Text=ProjectNotes.Text=PackageDetails.Text="";
        ProjectTitle.ToolTip=null;
    }
    async void TargetClick(object sender,RoutedEventArgs e)
    {
        if(!ReviewTarget.IsEnabled)return;
        var dialog=new OpenFileDialog
        {
            Title=TextOf("选择只读预查的工程描述文件"),Filter=TextOf("UE 工程描述文件 (*.uproject)|*.uproject"),
            CheckFileExists=true,Multiselect=false,RestoreDirectory=true,AddToRecent=false,DereferenceLinks=false
        };
        if(dialog.ShowDialog(Window.GetWindow(this))==true)await InspectProjectAsync(dialog.FileName);
    }
    public Task InspectProjectAsync(string file)=>Execute(async()=>{
        ClearStatic();
        if(!model.CanInspect || Dirty || Stale || model.PendingRefresh)return;
        var scope=model.Desk?.ScopeEpoch;
        var catalog=model.Page?.CatalogRev;
        Feedback.Text=TextOf("正在核对项目、主附文件与依赖，请稍候…");
        ProjectReview result;
        try{result=await model.InspectAsync(current,file);}
        catch(CoreError e) when(e.Code is "Blocked" or "InvalidInput")
        {
            Feedback.Text=TextOf("无法确认工程或原件。请核对描述文件、引擎版本、Content、链接与访问权限。没有写入工程。");
            return;
        }
        if(Dirty||Stale||scope!=model.Desk?.ScopeEpoch||model.PendingRefresh||catalog!=model.Page?.CatalogRev||!IsLoaded)
        {
            Feedback.Text=TextOf("方案或资料已变化，请重新核对后预查。");
            return;
        }
        LastReview=result;reviewScope=scope;reviewCatalog=catalog;
        ProjectTitle.Text=$"{result.Name}   ·   UE {result.Engine}";
        ProjectTitle.ToolTip=file;
        ProjectSummary.Text=IsEnglish?ProjectText.Heading(result.Status):result.Message;
        Breakdown.Text=Phrase($"确定 {result.Approved.Length} 件    涉及 {result.Ledger.Length} 个包    硬引用 {result.Ledger.Sum(x=>x.Hard.Length)}    软引用 {result.Ledger.Sum(x=>x.Soft.Length)}    插件声明 {result.Plugins.Length}");
        ProjectNotes.Text=ProjectText.Findings(result);
        if(model.CanSaveReport && result.ScopeEpoch==scope && result.CatalogRev==catalog && result.Ambiguous!=null)
        {
            reviewedDescriptor=file;
            ReportExport.Visibility=Visibility.Visible;
        }
        DescriptorInfo.Text=Phrase($"目标    {file}\nContent 身份    {result.ContentIdentity}\n描述文件 SHA-256    {result.DescriptorHash}\n代码模块 {result.Modules.Length}    {string.Join("、",result.Modules)}\n")+
            string.Join("\n",result.Plugins.Select(p=>$"{(p.Enabled?TextOf("声明启用"):TextOf("已禁用"))}   {p.Name}"));
        FilterEvidence(this,new RoutedEventArgs());
        StaticReport.Visibility=Visibility.Visible;
        Feedback.Text=Phrase($"第 {result.Revision} 版确定项    仅供核对，未启动 UE。");
        EditorScroll.UpdateLayout();
        var origin=StaticReport.TranslatePoint(new Point(0,0),EditorScroll);
        EditorScroll.ScrollToVerticalOffset(EditorScroll.VerticalOffset+origin.Y);
    });
    async void ExportClick(object sender,RoutedEventArgs e)=>await SaveReportAsync();

    public Task SaveReportAsync()=>Execute(async()=>
    {
        if(Dirty || Stale || LastReview is not {} visible || reviewedDescriptor is not {} file)return;
        ExportLocation.Clear();
        ExportLocation.Visibility=Visibility.Collapsed;
        Feedback.Text=TextOf("正在重新核对方案、来源与目标文件…");
        try
        {
            var path=await model.ExportPreflightAsync(current,file,visible,
                ()=>IsLoaded && !Dirty && !Stale && ReferenceEquals(LastReview,visible) && reviewedDescriptor==file);
            ExportLocation.Text=path;
            ExportLocation.Visibility=Visibility.Visible;
            Feedback.Text=TextOf("清单已保存到当前资料库。可复制清单路径查看。");
        }
        catch(CoreError)
        {
            ClearStatic();
            Feedback.Text=TextOf("未能重新核实预查结果。没有导出，请刷新方案后重新预查。");
        }
        catch(Exception)
        {
            Feedback.Text=TextOf("无法保存清单。请核对当前资料位置、写入权限和剩余空间。");
        }
    });

    PackageFacts[] visibleFacts=[];
    void FilterEvidence(object sender,RoutedEventArgs e)
    {
        if(LastReview is not {} data)return;
        var text=FindPackage.Text.Trim();
        var rows=data.Ledger.Select((fact,index)=>(fact,index)).Where(row=>
            (WarningsOnly.IsChecked!=true || row.fact.Warnings.Length>0) &&
            (row.fact.Key.Contains(text,StringComparison.OrdinalIgnoreCase) ||
             row.fact.Package.Contains(text,StringComparison.OrdinalIgnoreCase))).ToArray();
        visibleFacts=rows.Select(row=>row.fact).ToArray();
        VisibleCount.Text=$"{visibleFacts.Length} / {data.Ledger.Length}";
        PackageDetails.Text=visibleFacts.Length==0?TextOf("清单内没有符合条件的包。"):"";
        PackageList.SelectedIndex=-1;
        PackageList.ItemsSource=rows.Select(row=>
            $"P{row.index+1}    {ProjectText.Label(row.fact)}    {(row.fact.Package.Length>0?row.fact.Package:row.fact.Key)}").ToArray();
        if(visibleFacts.Length!=0)PackageList.SelectedIndex=Math.Max(0,Array.FindIndex(visibleFacts,f=>f.Comparison=="different"));
        RefreshPackage();
    }
    void SelectPackage(object sender,SelectionChangedEventArgs e)=>RefreshPackage();
    void RefreshPackage()
    {
        if(LastReview==null || PackageList.SelectedIndex<0 || PackageList.SelectedIndex>=visibleFacts.Length)return;
        var item=visibleFacts[PackageList.SelectedIndex];
        EntryAssets.Visibility=CurrentPlan!=null && item.Roots?.Length>0?Visibility.Visible:Visibility.Collapsed;
        PackageDetails.Text=ProjectText.Details(item,model.LabelFor(item.SourceId));
        PackageDetails.ScrollToHome();
    }
}
