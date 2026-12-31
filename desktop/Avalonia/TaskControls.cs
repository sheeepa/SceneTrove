using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.Presentation;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed partial class LibraryDialogs
{
    async Task<Control> WorkControlsAsync(Action<Func<Task>> after)
    {
        var stats=await model.PendingAsync(false);
        var plan=model.Jobs==null?null:await model.Jobs.InspectAsync(default);
        var body=Stack();
        var summary=Text(model.BackgroundPaused?Say("后台任务已暂停","Background work paused"):
            stats.Length==0?Say("当前没有未完成的任务","No pending tasks"):
            Say($"待处理 {stats.Sum(s=>s.Count)} 项",$"{stats.Sum(s=>s.Count)} tasks pending"));
        summary.FontSize=16;
        summary.FontWeight=FontWeight.SemiBold;
        body.Children.Add(summary);
        foreach(var row in stats)body.Children.Add(Text(row.Name+"    ·    "+row.Status,true));
        if(plan is {State:"failed"})body.Children.Add(Text(Say("索引未完成，核对原因后重试。","Index incomplete. Review before retrying.")+"   "+plan.Problem));
        var actions=new WrapPanel();
        void Add(string label,string name,Func<Task> run)
        {
            var b=Button(label,()=>after(run));
            b.Margin=new(0,0,8,4);
            b.Name=name;
            actions.Children.Add(b);
        }
        if(model.BackgroundPaused)Add(Say("继续扫描和索引","Resume scans and indexing"),"BackgroundResume",model.ContinueBackgroundAsync);
        else Add(Say("暂停后台任务","Pause background work"),"BackgroundHold",model.HoldBackgroundAsync);
        if(model.Jobs is {} schedule && plan!=null)
        {
            if(plan.State is "running" or "queued")
                Add(Say("仅暂停 AI 索引","Pause AI index only"),"IndexHold",()=>schedule.ControlAsync("pause",plan,default));
            if(!model.BackgroundPaused && plan.State is "paused" or "failed")
                Add(plan.State=="paused"?Say("继续 AI 索引","Resume AI index"):Say("重试 AI 索引","Retry AI index"),
                    "IndexResume",()=>schedule.ControlAsync("resume",plan,default));
        }
        body.Children.Add(actions);

        var pace=new ComboBox
        {
            Name="ScanPace",ItemsSource=new[]{Say("节能","Economy"),Say("均衡","Balanced"),Say("高性能","Performance")},
            SelectedIndex=(int)Desk.Pace,MinWidth=138
        };
        pace.SelectionChanged+=(_,_)=>{if(pace.SelectedIndex>=0)Desk.Pace=(ScanPace)pace.SelectedIndex;};
        var label=Text(Say("扫描节奏","Scan pace"));
        label.VerticalAlignment=VerticalAlignment.Center;
        body.Children.Add(Line(label,pace));
        body.Children.Add(Text(Say("只调节扫描、解析和预览批次之间的间隔。本次开库有效。暂停后台不会中断正在提交的文件。",
            "This session setting changes the gap between scan, analysis and preview batches. Files being committed can finish."),true));

        if(owner is StudioWindow studio)
        {
            var memory=studio.Pictures;
            int[] sizes=[32,80,128];
            var cap=new ComboBox {Name="PreviewBudget",ItemsSource=sizes.Select(k=>k+" MiB").ToArray(),
                SelectedIndex=Array.IndexOf(sizes,(int)(memory.LimitBytes>>20)),MinWidth=120};
            cap.SelectionChanged+=(_,_)=>{if(cap.SelectedIndex>=0)memory.Limit(sizes[cap.SelectedIndex]);};
            var limit=Text(Say("预览缓存上限","Preview cache limit"));
            limit.VerticalAlignment=VerticalAlignment.Center;
            var release=Button(Say("释放空闲预览","Free idle previews"),()=>after(async()=>
            {
                if(await AskAsync(owner,Say("释放空闲预览","Free idle previews"),
                    Say("仅释放本窗口中未显示的预览内存。再次查看时按需读取。保留磁盘文件、封面和索引。",
                        "Free unused preview memory in this window. Previews reload on demand. Disk files, covers and indexes stay intact."),
                    Say("释放","Free")))memory.Trim(true);
            }));
            release.Name="ReleaseIdlePreviews";
            body.Children.Add(Line(limit,cap,release));
            body.Children.Add(Text(Say($"按像素估算，缓存 {memory.CacheBytes/1048576d:N2} MiB，空闲 {memory.IdleBytes/1048576d:N2} MiB。",
                $"Pixel estimate   {memory.CacheBytes/1048576d:N2} MiB cached, {memory.IdleBytes/1048576d:N2} MiB idle."),true));
        }
        return new Border {Padding=new(15,13),CornerRadius=new(7),Background=Brush.Parse("#303136"),Child=body};
    }
}
