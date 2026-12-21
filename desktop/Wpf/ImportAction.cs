using System.Windows;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class SceneEditor
{
    Confirmation? permission;
    ImportIntent? pendingAction;
    void ForgetAction()
    {
        permission=null;
        pendingAction=null;
        ConfirmBar.Visibility=Visibility.Collapsed;
        CommitCard.Visibility=Visibility.Collapsed;
        IAgree.IsChecked=false;
        PrepareImport.IsEnabled=true;
    }
    void PresentPermission(Confirmation permit,ImportIntent intent,string label,string description)
    {
        pendingAction=intent;
        permission=permit;
        ConfirmationText.Text=description+TextOf("\n本次确认仅限此目标与当前版本，15 分钟内有效。");
        FinalCommit.Content=label;
        IAgree.IsChecked=false;
        ConfirmBar.Visibility=Visibility.Visible;
        FinalCommit.IsEnabled=false;
        ConfirmationText.BringIntoView();
    }
    void CheckIntent(object sender,RoutedEventArgs e)
    {
        if(FinalCommit!=null)FinalCommit.IsEnabled=permission!=null && IAgree.IsChecked==true;
    }
    async void ArmImport(object sender,RoutedEventArgs e)=>await Execute(async ()=>{
        if(Dirty || Stale || model.PendingRefresh || CurrentPlan is not {} p || SelectedTarget?.TargetId!=p.TargetId)return;
        var intent=Workspace.CommitIntent(p);
        Feedback.Text=TextOf("正在复核文件和目标状态…");
        var ticket=await model.RequestPermission(intent);
        if(!IsLoaded || CurrentPlan!=p || Stale || Dirty || model.PendingRefresh || SelectedTarget?.TargetId!=p.TargetId){
            await model.CancelPermission(ticket);return;
        }
        PrepareImport.IsEnabled=false;
        Feedback.Text=TextOf("仔细核对目标，勾选确认后再导入。");
        PresentPermission(ticket,intent,TextOf("确认导入"),Phrase($"隔离工程  {p.TargetId}  ·  当前方案第 {p.PlanRev} 版\n")+
            Phrase($"{p.Approved.Length} 个确定项，新增 {p.Files} 个文件，{ulong.Parse(p.Bytes):N0} 字节，复用 {p.Reused} 包。不会覆盖已有内容。\n")+
            VerifiedNotes(p)+TextOf("撤回只移走本批新增且未改动的文件。\n")+SelectedTarget.Descriptor);
    });
    async void CancelAction(object sender,RoutedEventArgs e)=>await Execute(async ()=>{
        if(permission==null)return;
        var ticket=permission;
        permission=null;pendingAction=null;
        ConfirmBar.Visibility=Visibility.Collapsed;
        PrepareImport.IsEnabled=true;
        await model.CancelPermission(ticket);
        Feedback.Text=TextOf("已取消本次确认。");
    });
    async void CommitAction(object sender,RoutedEventArgs e)=>await Execute(async ()=>{
        if(permission is not {} permit || pendingAction is not {} intent || IAgree.IsChecked!=true ||
            Dirty || Stale || model.PendingRefresh || SelectedTarget?.TargetId!=intent.TargetId)return;
        if(intent.Action=="commit" && CurrentPlan?.Seal!=intent.Seal)return;
        ForgetAction();
        Feedback.Text=TextOf("正在重新核对本次清单。请勿同时打开工程。");
        var result=await model.ConfirmAsync(intent,permit,p=>{
            Feedback.Text=$"{Workspace.ImportStatusText(p.Phase)}   {p.Done} / {p.Total}";
        });
        ClearStatic();
        Feedback.Text=Phrase($"{Workspace.ImportStatusText(result.State)}。新增 {result.Files} 个文件，复用 {result.Reused} 包。");
        LastImport.Text=Phrase($"目标 {result.TargetId}    操作 {result.Operation}");
    });
}
