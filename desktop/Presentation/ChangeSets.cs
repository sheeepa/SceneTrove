using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed record NoteRow(Asset Asset,string Source,string? Note)
{
    public string Type=>new Tile(Asset).Role;
}
public sealed record NoteBatch(Desk Snapshot,NoteRow[] Rows);
public sealed record RecoveryInfo(string Title,string Summary,DateTime When);
public enum FeedbackKind { None, Completed, Undo, Conflict, Unknown, Reconnect }

public sealed partial class Workspace
{
    internal sealed record ChangeSet(Edit Request,Edit Inverse,RecoveryInfo Info);
    static string NextRevision(string rev)=>checked(ulong.Parse(rev)+1).ToString();
    static CoreError Mismatch()=>new("RevisionConflict",TextOf("资料已变化，请核对最新记录。"));
    static CoreError TooMany()=>new("InvalidInput",TextOf("一次最多处理 512 件，请缩小选择范围。"));
    Desk RequireDesk()=>Desk!=null && Online && !Saving && PendingOperation==null
        ?Desk:throw new CoreError("Busy",TextOf("请等当前操作核对完成。"));
    void CheckView(Desk before,Desk live,string expected,string current)
    {
        if(before.ScopeEpoch!=live.ScopeEpoch || before.CatalogRev!=live.CatalogRev || expected!=current)
        {
            FeedbackFor(FeedbackKind.Conflict,TextOf("最新记录与本次操作不同，未覆盖更改。")+
                (expected!=current?Phrase($"原修订 {expected}，现为 {current}。"):TextOf("来源或目录已变化，请重新核对。")));
            throw Mismatch();
        }
    }
    public string UnavailableText=>Phrase($"选材篮中有 {Desk?.Unavailable??0} 件不可用。请先核对来源，未移除任何记录。");
    Task<Outcome> Unchanged(string version)
    {
        Notify(TextOf("所选内容没有变化。"));
        return Task.FromResult(new Outcome(version,Desk!.EventSeq,[],false));
    }
    public Task<Outcome> AddAsync(IEnumerable<string> ids)=>ChangeMembersAsync(false,true,ids);
    public Task<Outcome> RemoveAsync(string id)=>ChangeMembersAsync(false,false,[id]);
    public Task<Outcome> ClearBasketAsync()
    {
        var current=RequireDesk();
        return ChangeMembersAsync(false,false,current.Basket,current);
    }
    public Task<Outcome> FavoriteAsync(string id,bool selected)=>ChangeMembersAsync(true,selected,[id]);
    public Task<Outcome> ChangeMembersAsync(bool favorites,bool insert,IEnumerable<string> ids,Desk? confirmed=null)
    {
        var live=RequireDesk();
        var view=confirmed??live;
        var rev=favorites?view.FavoriteRev:view.BasketRev;
        CheckView(view,live,rev,favorites?live.FavoriteRev:live.BasketRev);
        if(!favorites && live.Unavailable!=0)throw new CoreError("Blocked",UnavailableText);
        var current=favorites?view.Favorites:view.Basket;
        var requested=ids.Distinct().ToArray();
        Member[] changes;
        if(insert)
        {
            changes=requested.Except(current).Select((key,i)=>new Member(key,current.Length+i)).ToArray();
            if(!favorites && current.Length+changes.Length>512)throw TooMany();
        }
        else
        {
            var remove=requested.ToHashSet();
            changes=current.Select((id,i)=>new Member(id,i)).Where(item=>remove.Contains(item.AssetId)).ToArray();
        }
        if(changes.Length==0)return Unchanged(rev);
        if(changes.Length>512)throw TooMany();
        var shelf=favorites?"favorites":"basket";
        var delta=new Edit.Members(rev,view.ScopeEpoch,view.CatalogRev,shelf,insert,changes);
        var inverse=new Edit.Members(NextRevision(rev),view.ScopeEpoch,view.CatalogRev,shelf,!insert,changes);
        var count=changes.Length;
        string title=(favorites,insert) switch
        {
            (true,true)=>Phrase($"已收藏 {count} 件"),
            (true,false)=>Phrase($"已取消收藏 {count} 件"),
            (false,true)=>Phrase($"已加入选材篮 {count} 件"),
            _=>Phrase($"已移出选材篮 {count} 件")
        };
        var summary=Phrase($"操作前 {current.Length} 件，操作后 {current.Length+(insert?count:-count)} 件。");
        return SubmitAsync(delta,new(delta,inverse,new(title,summary,DateTime.Now)));
    }
    public async Task<NoteBatch> PrepareNotesAsync(IEnumerable<string> ids)
    {
        var view=RequireDesk();
        var keys=ids.Distinct().ToArray();
        if(keys.Length is 0 or >512)throw TooMany();
        var result=new List<NoteRow>(keys.Length);
        var loaded=LoadedTiles.Select(tile=>tile.Asset).ToDictionary(a=>a.AssetId);
        foreach(var key in keys)
        {
            var item=Page?.CatalogRev==view.CatalogRev?loaded.GetValueOrDefault(key):null;
            item??=(await ResolveAsync(key))?.Asset;
            if(item==null)throw Mismatch();
            result.Add(new(item,LabelFor(item.SourceId),view.Corrections.GetValueOrDefault(key)));
        }
        CheckView(view,RequireDesk(),view.CorrectionRev,Desk!.CorrectionRev);
        return new(view,result.ToArray());
    }
    public Task<Outcome> ChangeNotesAsync(NoteBatch prepared,string? note,string? form,bool keepNotes=false)
    {
        var view=prepared.Snapshot;
        CheckView(view,RequireDesk(),view.CorrectionRev,Desk!.CorrectionRev);
        var forward=new List<RevisionNote>();
        var inverse=new List<RevisionNote>();
        bool composition=false;
        foreach(var row in prepared.Rows)
        {
            var text=keepNotes?row.Note:note;
            bool changeForm=form!=null && row.Asset.Form!=form;
            if(text==row.Note && !changeForm)continue;
            composition|=changeForm;
            forward.Add(new(row.Asset.AssetId,text,changeForm?form:null));
            inverse.Add(new(row.Asset.AssetId,row.Note,changeForm?row.Asset.Form:null));
        }
        if(forward.Count==0)return Unchanged(view.CorrectionRev);
        if(forward.Count>512)throw TooMany();
        var request=new Edit.Annotations(view.CorrectionRev,view.ScopeEpoch,view.CatalogRev,forward.ToArray());
        var undo=new Edit.Annotations(NextRevision(view.CorrectionRev),
            composition?NextRevision(view.ScopeEpoch):view.ScopeEpoch,NextRevision(view.CatalogRev),inverse.ToArray());
        var info=new RecoveryInfo(Phrase($"已更正 {forward.Count} 件"),TextOf("撤销会恢复本次更正前的说明与组成，保留人工记录。"),DateTime.Now);
        return SubmitAsync(request,new(request,undo,info));
    }
    public async Task<Outcome> CorrectAsync(string id,string? note)=>
        await ChangeNotesAsync(await PrepareNotesAsync([id]),note,null);
}
