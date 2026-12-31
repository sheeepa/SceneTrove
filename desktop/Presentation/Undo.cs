using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    sealed record RecoveryStep(string Profile,string? Receipt,ChangeSet? Change,RecoveryInfo Info,
        string? List=null);
    internal sealed record InFlight(string Id,string Profile,Edit Request,ChangeSet? Change,bool Undo,
        WeakReference<Workspace> Owner);
    InFlight? pending=>activity.Pending;
    RecoveryStep? recent;
    long nextCheck;
    public RecoveryInfo? MostRecent=>recent?.Info;
    public bool LastWasCondition=>recent is {Change:null};
    public string? ReconnectSource {get;private set;}
    public void OfferedReconnect(string id)
    {
        ReconnectSource=id;
        FeedbackFor(FeedbackKind.Reconnect,TextOf("已解除链接。原件与已保存的选材记录均保留。"));
    }
    public bool CanUndo=>recent!=null && Online && (recent.Change==null || Desk!=null) && !Saving && PendingOperation==null;
    [ObservableProperty] public partial string FeedbackText {get;private set;}="";
    [ObservableProperty] public partial FeedbackKind Feedback {get;private set;}

    void FeedbackFor(FeedbackKind kind,string text)
    {
        FeedbackText=text;
        Feedback=kind;
        OnPropertyChanged(nameof(MostRecent));
        OnPropertyChanged(nameof(CanUndo));
    }
    public void HideFeedback()
    {
        if(PendingOperation==null)FeedbackFor(FeedbackKind.None,"");
    }
    static string RevisionFor(Edit edit,Desk view)=>edit switch
    {
        Edit.Members {Shelf:"favorites"}=>view.FavoriteRev,
        Edit.Members or Edit.Basket=>view.BasketRev,
        Edit.Annotations=>view.CorrectionRev,
        _=>throw new InvalidOperationException()
    };
    static bool InContext(Edit command,Desk view)=>command switch
    {
        Edit.Members e=>e.ScopeEpoch==view.ScopeEpoch && e.CatalogRev==view.CatalogRev,
        Edit.Annotations e=>e.ScopeEpoch==view.ScopeEpoch && e.CatalogRev==view.CatalogRev,
        _=>false
    };
    void Conflict(Edit command)
    {
        string message=TextOf("最新记录与本次操作不同，未覆盖更改。");
        if(Desk is {} view && command is Edit.Members or Edit.Annotations or Edit.Basket)
        {
            var current=RevisionFor(command,view);
            message+=current!=command.ExpectedRev?
                Phrase($"原修订 {command.ExpectedRev}，现为 {current}。"):TextOf("来源或目录已变化，请重新核对。");
            if(command is Edit.Members m)
            {
                int count=m.Shelf=="basket"?view.Basket.Length:view.Favorites.Length;
                message+=Phrase($"当前可见 {count} 件。");
            }
        }
        FeedbackFor(FeedbackKind.Conflict,message);
    }
    void Uncertain()
    {
        nextCheck=Environment.TickCount64+3000;
        if(pending!=null)activity.Receipt(pending,true);
    }
    void FinishPending()
    {
        activity.Receipt(null,false);
        nextCheck=0;
    }
    async Task AcceptedAsync(InFlight item,Outcome saved)
    {
        if(item!=pending || item.Profile!=connection.Current?.ProfileId || saved.Revision!=NextRevision(item.Request.ExpectedRev) ||
           !ulong.TryParse(saved.EventSeq,out var seq) || seq==0)throw new InvalidDataException();
        if(item.Request is Edit.Annotations)await PollAsync();
        await SyncDeskAsync();
        if(item.Profile!=connection.Current?.ProfileId || Desk==null || !ulong.TryParse(Desk.EventSeq,out var seen) || seen<seq)
            throw new InvalidDataException();
        FinishPending();
        var target=item.Owner.TryGetTarget(out var creator) && !creator.disposed?creator:this;
        if(item.Undo)
        {
            target.recent=null;
            target.FeedbackFor(FeedbackKind.Completed,TextOf("已撤销本次操作。"));
        }
        else if(item.Change is {} recorded)
        {
            target.recent=new(item.Profile,item.Id,recorded,recorded.Info);
            if(RevisionFor(recorded.Inverse,Desk)!=saved.Revision || !InContext(recorded.Inverse,Desk))
                target.Conflict(recorded.Inverse);
            else target.FeedbackFor(FeedbackKind.Undo,recorded.Info.Title);
        }
        else if(Feedback==FeedbackKind.Unknown)FeedbackFor(FeedbackKind.Completed,TextOf("已核对上次保存结果。"));
    }
    async Task RefreshConflictAsync()
    {
        try
        {
            await PollAsync();
            if(PendingRefresh)await RefreshAsync(false);
            await SyncDeskAsync();
        }
        catch(Exception){Notify(TextOf("请检查资料库连接，再重新核对。"));}
    }

    async Task<Outcome> SubmitAsync(Edit edit,ChangeSet? step,bool undo=false)
    {
        var view=RequireDesk();
        if((ports?.Selection ?? client as ISelection) is not ISelection selections || connection.Current is not {} session)throw Mismatch();
        if(edit is Edit.Members or Edit.Annotations &&
           (!InContext(edit,view) || RevisionFor(edit,view)!=edit.ExpectedRev))
        {
            Conflict(edit);
            throw Mismatch();
        }
        var item=new InFlight(Guid.NewGuid().ToString("N"),session.ProfileId,edit,step,undo,new(this));
        Saving=true;
        activity.Receipt(item,false);
        try
        {
            Outcome receipt;
            try{receipt=await selections.ChangeAsync(edit,item.Id,lifetime.Token);}
            catch(CoreError error)
            {
                FinishPending();
                if(error.Code is "RevisionConflict" or "ScopeChanged" or "NotVisible" or "OperationMismatch")
                {
                    await RefreshConflictAsync();
                    Conflict(edit);
                }
                else FeedbackFor(FeedbackKind.Conflict,error.Message);
                throw;
            }
            await AcceptedAsync(item,receipt);
            return receipt;
        }
        catch(Exception) when(pending==item)
        {
            Uncertain();
            throw new CoreError("Unconfirmed",FeedbackText);
        }
        finally {Saving=false;}
    }

    public async Task ReconcileAsync()
    {
        if(!activity.Unconfirmed || activity.Verifying || pending is not {} item || (ports?.Selection ?? client as ISelection) is not ISelection store || Saving || !Online)return;
        if(item.Profile!=connection.Current?.ProfileId){Uncertain();return;}
        Saving=true;
        activity.Verifying=true;
        try
        {
            var receipt=await store.LookupAsync(item.Id,lifetime.Token);
            await AcceptedAsync(item,receipt);
            Notify(TextOf("已核对上次保存结果。"));
        }
        catch(Exception){Uncertain();}
        finally{activity.Verifying=false;Saving=false;}
    }
    public void RememberQueryClear(string? prior)=>RememberConditions(prior);
    internal void RememberConditions(string? list)
    {
        if(connection.Current==null || Page==null || Page.ListId==list || !CanGoBack || PendingOperation!=null)return;
        var summary=new RecoveryInfo(TextOf("查找条件已更新"),TextOf("恢复上一组条件。图片失效时保留文字并重新选图。"),DateTime.Now);
        recent=new(connection.Current.ProfileId,null,null,summary,Page.ListId);
        FeedbackFor(FeedbackKind.Undo,summary.Title);
    }
    public async Task<bool> UndoAsync()
    {
        if(!CanUndo || recent is not {} item || connection.Current?.ProfileId!=item.Profile)return false;
        if(item.Change==null)
        {
            if(Page?.ListId!=item.List || !CanGoBack)
            {
                FeedbackFor(FeedbackKind.Conflict,TextOf("当前列表已变化，请使用前进或后退核对条件。"));
                return false;
            }
            recent=null;
            await BackAsync();
            FeedbackFor(FeedbackKind.Completed,NeedsPicture?TextOf("图片授权已失效，已保留文字。请重新选图。"):TextOf("已恢复上一组条件。"));
            return true;
        }
        var inverse=item.Change.Inverse;
        try
        {
            await SubmitAsync(inverse,null,true);
            return true;
        }
        catch(CoreError error) when(error.Code is "RevisionConflict" or "ScopeChanged" or "NotVisible" or "Blocked")
        {
            if(Feedback!=FeedbackKind.Conflict)Conflict(inverse);
            return false;
        }
    }
}
