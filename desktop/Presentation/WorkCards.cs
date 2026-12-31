using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public enum WorkAction { None, Pause, Continue, Retry, PauseIndex, ResumeIndex, ReviewIndex, Manage }

public sealed record WorkCard(string Id,string Title,string Phase,string Summary,string? Operation,
    string Updated,WorkAction Action,string Label,SourceItem? Source=null,SearchState? Index=null,
    double? Fraction=null,bool Running=false,bool Warning=false)
{
    public bool HasAction=>Action!=WorkAction.None;
    public bool Measured=>Running && Fraction.HasValue;
    public double Percentage=>(Fraction??0)*100;
    public bool CanDetach=>Source is {State:"active",CanContinue:true} && !Running && Action is WorkAction.Continue or WorkAction.Retry;
}

internal sealed class WorkTiming
{
    readonly Queue<(long Time,int Count)> samples=new();
    string? stage;
    public int? Remaining {get;private set;}
    public void Sample(string? key,int done,int total,long time)
    {
        if(key==null || key!=stage || done>=total || done<0 || samples.Count>0 && done<samples.Last().Count)
        {
            samples.Clear();
            stage=key;
            Remaining=null;
        }
        if(key==null || total<=done || done<0)return;
        if(samples.Count>0 && time-samples.Last().Time<1000)return;
        samples.Enqueue((time,done));
        if(samples.Count>8)samples.Dequeue();
        Remaining=null;
        if(samples.Count<4 || time-samples.Peek().Time<6000)return;
        var first=samples.Peek();
        var middle=samples.ElementAt(samples.Count/2);
        double before=(double)(middle.Count-first.Count)/(middle.Time-first.Time);
        double after=(double)(done-middle.Count)/(time-middle.Time);
        if(before<=0 || after<=0 || Math.Max(before,after)>1.5*Math.Min(before,after))return;
        double estimate=(double)(total-done)*(time-first.Time)/(done-first.Count)/60000;
        if(estimate is >0 and <=1440)Remaining=(int)Math.Ceiling(estimate);
    }
}

public sealed partial class Workspace
{
    static string TimeLabel(DateTime time)=>time==default?"":Phrase($"更新于 {time:HH:mm:ss}");
    public string IndexEstimate=>activity.Rate.Remaining is int minutes?Phrase($"预计剩余约 {minutes} 分钟"):"";
    public IReadOnlyList<WorkCard> Tasks
    {
        get
        {
            if(!Local)return [];
            var result=new List<WorkCard>();
            var active=activity.Active;
            foreach(var item in Sources.Where(s=>s.State!="disabled").OrderByDescending(s=>s.SourceId==active?.Source)
                       .ThenByDescending(s=>s.CanContinue))
                result.Add(SourceCard(item,active?.Source==item.SourceId?active:null));
            if(CanSearch && ObservedIndex is {} status)
            {
                var index=IndexCard(status);
                if(status.Running || status.Fault!=null || status.Saved!=null || IntelligenceNote.Length>0)
                    result.Insert(active==null || result.Count==0?0:1,index);
                else result.Add(index);
            }
            else if(IntelligenceNote.Length>0)
                result.Add(new("smart",TextOf("智能搜索"),TextOf("等待确认"),IntelligenceNote,null,"",
                    WorkAction.ReviewIndex,TextOf("查看详情")));
            if(activity.Backup is {} op)
                result.Insert(0,new("backup",TextOf("备份本机资料"),TextOf("正在备份"),TextOf("正在备份独立资料库，请保持窗口开启。"),
                    op,TimeLabel(activity.BackupAt),WorkAction.None,"",Running:true));
            return result;
        }
    }

    WorkCard SourceCard(SourceItem source,BatchView? run)
    {
        string id=source.SourceId,name=LabelFor(id),time=TimeLabel(run==null?activity.InventoryAt:activity.SeenAt);
        if(run!=null)
        {
            var saving=run.Saving;
            var hint=saving?TextOf("正在保存当前批次，链接会保留。"):run.Summary;
            return new(id,name,saving?TextOf("正在暂停"):run.Title,hint,run.Operation,time,
                CanPauseScan?WorkAction.Pause:WorkAction.None,TextOf("暂停并保留"),source,
                Fraction:saving?null:Ratio(run.Count,run.Total),Running:true);
        }
        var error=activity.FailedSource==id?activity.Problem:null;
        string phase=source.State switch
        {
            "offline"=>TextOf("目录离线"),"review"=>TextOf("原件身份待核对"),
            _ when error!=null || source.Phase=="failed"=>TextOf("处理未完成"),
            _ when source.Phase=="paused"=>TextOf("文件扫描已暂停"),
            _ when source.Phase=="ready"=>TextOf("等待扫描"),
            _ when source.PendingPackages>0=>TextOf("解析已暂停"),
            _ when source.PendingPreviews>0=>TextOf("预览已暂停"),
            _ when source.Phase=="complete"=>TextOf("已核对"),
            _=>TextOf("待核对")
        };
        var action=source.State!="active"?WorkAction.Manage:
            source.Phase=="failed" || error!=null && source.Phase!="scanning"?WorkAction.Retry:
            source.CanContinue?WorkAction.Continue:WorkAction.None;
        string detail=source.State!="active"?TextOf("请检查原位置，再核对来源身份。"):
            source.Phase is "paused" or "failed"?Phrase($"已检查 {source.Seen:N0} 项。继续时将复核目录并复用已保存的结果。"):
            source.Phase=="complete"?Phrase($"文件 {source.Files:N0} 份  ·  待解析 {source.PendingPackages:N0} 份  ·  待核对预览 {source.PendingPreviews:N0} 份"):
            source.Phase=="ready"?TextOf("已链接，等待首次扫描。"):TextOf("没有取得完整回执。请先核对来源状态。");
        string label=action switch {WorkAction.Manage=>TextOf("管理来源与备份"),WorkAction.Retry=>TextOf("重新核对"),_=>TextOf("继续处理")};
        return new(id,name,phase,error==null?detail:error+"  "+detail,null,time,Scanning?WorkAction.None:action,label,source,
            Warning:error!=null || source.Phase=="failed" || source.State!="active");
    }

    static double? Ratio(int count,int? total)=>total is >0 && count>=0 && count<=total?(double)count/total.Value:null;
    public static (int Count,int Total) IndexCounts(SearchState s)=>s.Phase switch
    {
        "captions" when s.Purpose=="build"=>(s.Examined,s.Eligible),
        "pictures" or "neighbors" or "documents"=>(s.Done,s.Total),
        _=>(0,0)
    };
    public static string SearchCoverage(SearchState s)=>s.Assets>s.Covered && s.Partial?
        Phrase($"已可搜索 {s.Covered:N0} / {s.Assets:N0} 件，另有 {s.Assets-s.Covered:N0} 件待处理"):
        Phrase($"已可搜索 {s.Covered:N0} 件");
    public static string IndexSummary(SearchState s)
    {
        if(s.Partial && s.Phase is not ("pausing" or "activating"))
            return SearchCoverage(s)+Phrase($"  ·  已覆盖的物件中 {s.Covered-s.CoveredImages:N0} 件缺图");
        if(s.Phase=="checking")return Phrase($"已核对 {s.CheckedFiles:N0} 个本机文件。首次读取可能需要几分钟。");
        if(s.Phase=="activating")return TextOf("正在提交索引，完成前不能暂停。");
        if(s.Phase=="pausing")return TextOf("正在保存当前批次，请稍候。");
        if(s.Phase=="captions")
        {
            var count=IndexCounts(s);
            return (count.Total>0?Phrase($"本次核对 {count.Count:N0} / {count.Total:N0} 张  ·  "):"")+
                Phrase($"可用描述 {s.Captioned:N0} 份，新增 {s.Generated:N0} 份，失败 {s.Failures:N0} 份");
        }
        if(!s.Running && s.Saved is {} saved)
            return Phrase($"已保存 {saved.Vectors:N0} 条特征、{saved.Captions:N0} 份可用描述。");
        if(s.Total>0)return Phrase($"索引特征 {s.Done:N0} / {s.Total:N0} 条  ·  复用 {s.Reused:N0} 条")+
            (s.Failures>0?Phrase($"，{s.Failures:N0} 份识图失败"):"");
        return s.Running?TextOf("正在核对目录…"):TextOf("可按名称或路径查找");
    }
    WorkCard IndexCard(SearchState s)
    {
        var scope=s.Running?s.CaptionSource:s.Saved?.Source??s.CaptionSource;
        var title=TextOf("智能索引")+"  ·  "+(scope==null?TextOf("所有来源"):
            Sources.Any(i=>i.SourceId==scope && i.State=="active")?
            Phrase($"识图范围 {LabelFor(scope)}"):TextOf("原识图来源待核对"));
        var info=IndexSummary(s);
        var step=SearchStep(s);
        if(s.Phase=="paused" && s.Fault=="Busy")step=TextOf("资源不足或编辑器忙，已暂停");
        if(s.Purpose=="reopen" && s.Running)step=TextOf("恢复索引")+"  ·  "+step;
        if(s.Purpose=="rollback" && s.Running)step=TextOf("恢复上一版")+"  ·  "+step;
        if(s.Saved!=null && !s.Running && s.Phase is "ready" or "idle")step=TextOf("有未完成的建库批次");
        if(!s.Running && IntelligenceNote.Length>0)
        {
            if(CanHoldIndex)step=TextOf("等待资源");
            if(IntelligenceNote!=step)info=s.Saved==null?IntelligenceNote:IntelligenceNote+"  "+info;
        }
        if(s.Running && IndexEstimate!="")info+="  ·  "+IndexEstimate;
        var action=(s.Running && s.Phase is not ("pausing" or "activating")) || !s.Running && CanHoldIndex?
            WorkAction.PauseIndex:s.Running?WorkAction.None:s.Saved is {Config:1 or 17} && !Scanning?
            WorkAction.ResumeIndex:WorkAction.ReviewIndex;
        string label=action switch
        {
            WorkAction.PauseIndex=>s.Running?TextOf("暂停建库"):TextOf("暂停等待"),
            WorkAction.ResumeIndex=>TextOf("继续建立索引"),
            _=>TextOf("建库与更新")
        };
        var count=IndexCounts(s);
        return new("index",title,step,info,s.Operation,TimeLabel(activity.SearchAt),action,label,
            Index:s,Fraction:Ratio(count.Count,count.Total),Running:s.Running,Warning:s.Fault!=null || s.Failures>0);
    }
}
