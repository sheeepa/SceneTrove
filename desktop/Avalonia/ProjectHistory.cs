using Avalonia.Controls;
using Avalonia.Layout;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static partial class ProjectDialogs
{
    static string State(TrialReport row)=>row.State switch
    {
        "unknown" or "running"=>Say("待核对","Needs review"),
        "complete"=>Say("演练完成","Simulated"),
        "partial"=>Say("部分完成","Partial"),
        _=>Say("已停止","Stopped")
    };
    static string Counts(TrialReport row)=>Say(
        $"新增 {row.Added}    复用 {row.Reused}    撤回 {row.Removed}    待核 {row.Pending}    保留 {row.Retained}",
        $"Added {row.Added}    Reused {row.Reused}    Removed {row.Removed}    Pending {row.Pending}    Kept {row.Retained}");

    internal static async Task ReportAsync(Window owner,TrialReport receipt)
    {
        var panel=Stack(Text(State(receipt)),Text(Counts(receipt)),Text(receipt.Operation,true),
            Text(Say("仅记录演练结果，未调用真实宿主。可在「更多 → 模拟交付记录」核对。",
                "Simulation only. No real host was called. Review in More → Simulation history."),true));
        await ShowAsync(owner,Say("演练结果","Simulation result"),panel,null,584,315);
    }

    public static async Task HistoryAsync(Window owner,StudioShell model)
    {
        var app=model.Projects??throw new ReadFailure("not_available");
        var targets=app.Targets().Concat(app.SavedTargets()).ToArray();
        if(targets.Length==0){model.Inform(Say("暂无模拟目标。","No simulated targets yet."));return;}
        var choose=new ComboBox {ItemsSource=targets.Select(t=>Name(t)+(t.Session==""?Say(" · 重新连接"," · reconnect"):"")).ToArray(),
            SelectedIndex=targets.Length==1?0:-1,PlaceholderText=Say("选择模拟目标","Choose a simulated target"),
            HorizontalAlignment=HorizontalAlignment.Stretch};
        if(!await ShowAsync(owner,Say("模拟交付记录","Simulation history"),
            Stack(choose,Text(Say("只核对当前可见的记录。重开不会恢复执行批准。",
            "Review currently visible records only. Reopening does not renew approvals."),true)),
            Say("查看记录","View history"),620,245,()=>choose.SelectedIndex>=0))return;
        var target=targets[choose.SelectedIndex];
        if(target.Session=="")target=app.Reconnect(target.Id);
        var rows=await app.HistoryAsync(target.Session,default);
        if(rows.Length==0){model.Inform(Say("没有可见记录。","No visible records."));return;}
        var list=new ListBox {ItemsSource=rows.Select(r=>r.Operation[..8]+"   ·   "+State(r)+"   ·   "+Counts(r)).ToArray(),
            SelectedIndex=0,MaxHeight=232};
        var method=new ComboBox {ItemsSource=new[]{Say("核对原操作，不重新发送","Reconcile without resending"),
            Say("预览撤回范围","Preview undo"),Say("核对本批回库清单","Review this batch for return")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        if(!await ShowAsync(owner,Name(target),Stack(list,method),Say("继续","Continue"),720,426,
            ()=>list.SelectedIndex>=0))return;
        var pick=rows[list.SelectedIndex];
        if(method.SelectedIndex==0)
        {
            await ReportAsync(owner,await app.ReconcileAsync(target.Session,pick.Operation,default));
            return;
        }
        if(method.SelectedIndex==2)
        {
            var prior=await app.PreviewReturnAsync(target.Session,pick.Operation,[],default);
            var form=Stack(Text(Say("只读核对模拟目标的物件及必要依赖。已在库中的修订不重复收录。",
                "Read-only review of simulated objects and required inputs. Existing revisions are not imported again."),true));
            foreach(var row in prior.Items)
            {
                string verdict=row.State=="known"?Say("库内已有","Already in library"):
                    row.State=="not_found"?Say("目标不存在","Missing in target"):Say("需要复核","Needs review");
                form.Children.Add(Text($"{row.Name}    ·    {row.Source.AssetId[..8]}    ·    {verdict}"));
            }
            await ShowAsync(owner,Say("模拟回库清单","Simulated return list"),form,null,620,425);
            return;
        }
        var preview=await app.PreviewUndoAsync(target.Session,pick.Operation,default);
        var body=Stack(Text(Name(target)),Text(pick.Operation,true),
            Text(Say($"拟撤回 {preview.Remove} 个本次新增项，保留 {preview.Keep} 个。",
                $"Remove {preview.Remove} newly created items and keep {preview.Keep}.")),
            Text(Say("只更改模拟记录。已复用、已修改、有后续引用或状态未知的对象保留。",
                "Simulation only. Reused, changed, referenced or uncertain objects stay in place."),true));
        if(!await ShowAsync(owner,Say("撤回演练","Undo simulation"),body,preview.Remove==0?null:
            Say("确认撤回","Undo"),585,360) || preview.Remove==0)return;
        await ReportAsync(owner,await app.UndoAsync(preview.Ticket,default));
    }
}
