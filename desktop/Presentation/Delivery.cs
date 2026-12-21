using Shijing.Contracts;
namespace Shijing.Presentation;

public sealed class Delivery(IDelivery service)
{
    public DeliveryReply? Current {get;private set;}
    public bool Unknown {get;private set;}=true;
    public bool Pending=>!Unknown && Current?.Ticket!=null;
    public string? Next=>Unknown?null:Current?.Step switch
    {
        "Ready"=>"publish","Committed"=>"undo","Undoing" or "Restoring"=>"repair",_=>null
    };
    public string Action=> Next switch
    {
        "publish"=>TextOf("写入本批新增文件"),"undo"=>TextOf("撤回本批新增文件"),"repair"=>TextOf("补回已移走的文件"),_=>TextOf("等待核对")
    };
    public string State=>Unknown?TextOf("操作结果待核对"):Current?.Step switch
    {
        "Ready"=>TextOf("预查与引擎验证已完成"),
        "Committed"=>TextOf("本批文件已写入"),
        "Undone"=>TextOf("已撤回，新增文件已移入保留区"),
        "Undoing" or "Restoring"=>TextOf("撤回未完成。请核对后选择补回"),
        "Publishing" or "Published" or "Staging" or "Accepted" or "Prepared"=>TextOf("写入未完成。保留现场，未继续操作"),
        _=>TextOf("证据不完整，请保留现场")
    };
    public async Task ConnectAsync(CancellationToken ct)
    {
        Unknown=true;
        var session=await service.ConnectAsync(ct);
        if(session.Major!=1 || !session.Capabilities.Contains("controlledReview"))
            throw new InvalidDataException(TextOf("没有受控工程操作权限"));
        await RefreshAsync(ct);
    }
    async Task Apply(Func<Task<DeliveryReply>> send,string? proposed=null)
    {
        var before=Current;
        Unknown=true;
        var next=await send();
        if(string.IsNullOrEmpty(next.Operation)||next.Proof.Length!=64||
           string.IsNullOrEmpty(next.Target)||next.Added<=0||next.Reused<0||!ulong.TryParse(next.Bytes,out _)||
           (next.Ticket!=null)!=(proposed!=null) || next.Action!=proposed ||
           before!=null && (next.Proof!=before.Proof || next.Operation!=before.Operation || next.Target!=before.Target ||
               next.Added!=before.Added || next.Reused!=before.Reused || next.Bytes!=before.Bytes ||
               !next.Names.SequenceEqual(before.Names)))
            throw new InvalidDataException(TextOf("批次或目标已变化"));
        Current=next; Unknown=false;
    }
    public Task RefreshAsync(CancellationToken ct)=>Apply(()=>service.StatusAsync(ct));
    public Task PrepareAsync(CancellationToken ct)
    {
        if(Pending || Next is not {} action)throw new InvalidOperationException();
        return Apply(()=>service.PrepareAsync(action,ct),action);
    }
    public Task CancelAsync(CancellationToken ct)
    {
        if(!Pending || Current?.Ticket is not {} key)throw new InvalidOperationException();
        return Apply(()=>service.CancelAsync(key,ct));
    }
    public Task ConfirmAsync(CancellationToken ct)
    {
        if(!Pending || Current is not {Action:{} action,Ticket:{} key} item || action!=Next)throw new InvalidOperationException();
        return Apply(()=>service.ConfirmAsync(item.Operation,action,key,ct));
    }
}
