using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.Modules.Selection.Contracts;
using SceneTrove.Modules.Selection.Domain;
using static SceneTrove.StudioHost.LibraryScope;

namespace SceneTrove.StudioHost;

internal sealed class SelectionService(LibraryScope scope,RootStore roots,SelectionStore store) : ISelection,ISelectionUpdates
{
    public ApplicationBasket? Shared { get;set; }
    public bool BasketReady {get;set;}=true;
    public bool BasketChanged(string version)=>Shared is {} basket && basket.Version.ToString()!=version;
    public Task<Desk> ReadAsync(CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        var id=view.Stamp.LibraryId;
        var current=view.Assets.Select(x=>x.Reference(id)).ToHashSet();
        var records=store.Get();
        var notes=store.Notes();
        var shared=BasketReady?Shared?.Local(current):new BasketState(0,[]);
        var available=(shared?.Items??records.Basket.Where(current.Contains)).Select(a=>a.AssetId).ToArray();
        var scenes=records.Scenes.Where(s=>!s.Collection).Select(s=>new Scene(s.Id,s.Name,s.Note,s.Revision.ToString(),
            s.Choices.Select(c=>new Choice(c.Id,c.Asset is {} a && current.Contains(a)?a.AssetId:null,c.Chosen,c.Note)).ToArray(),s.File)).ToArray();
        var result=new Desk(roots.Sequence.ToString(),view.Stamp.ScopeEpoch,(shared?.Version??records.BasketVersion).ToString(),
            records.FavoriteVersion.ToString(),notes.Version.ToString(),available,shared==null?records.Basket.Length-available.Length:0,
            records.Favorites.Where(current.Contains).Select(a=>a.AssetId).ToArray(),
            notes.Notes.Where(r=>current.Contains(r.Asset)).ToDictionary(n=>n.Asset.AssetId,n=>n.Note),scenes,view.Stamp.CatalogRev);
        scope.Verify(view.Stamp,ct);
        return Task.FromResult(result);
    }

    static Outcome OutcomeOf(SelectionReceipt receipt)=>new(receipt.Revision.ToString(),receipt.Sequence.ToString(),receipt.Approved);

    public Task<Outcome> ChangeAsync(Edit edit,string operation,CancellationToken ct)
    {
        try
        {
            var view=scope.Browsable(ct);
            var digest=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(edit,edit.GetType())));
            if (!BasketReady && edit is Edit.Members {Shelf:"basket"}) throw Error("Blocked");
            if (store.Find(operation,digest) is {} prior) return Task.FromResult(OutcomeOf(prior));
            if(Shared is {} shared)
            {
                if(shared.Previous(view,operation,digest) is {} saved) return Task.FromResult(saved);
                if(edit is Edit.Members {Shelf:"basket"} membersEdit)
                    return Task.FromResult(shared.Change(view,membersEdit,operation,digest,ct));
            }
            var active=view.Assets.ToDictionary(a=>a.Id);
            AssetReference Resolve(string id)
            {
                if (!active.TryGetValue(id,out var entry)) throw Error("NotVisible");
                return entry.Reference(view.Stamp.LibraryId);
            }
            var records=store.Get();
            SelectionRecord next;
            long revision;
            string[] accepted=[];
            switch(edit)
            {
                case Edit.Members command:
                {
                    if (command.ScopeEpoch!=view.Stamp.ScopeEpoch || command.CatalogRev!=view.Stamp.CatalogRev)
                        throw Error("ScopeChanged");
                    bool basket=command.Shelf=="basket";
                    if (!basket && command.Shelf!="favorites") throw Error("InvalidInput");
                    long version=basket?records.BasketVersion:records.FavoriteVersion;
                    if (version.ToString()!=command.Revision) throw Error("RevisionConflict");
                    var before=basket?records.Basket:records.Favorites;
                    var changes=command.MembersList.Select(m=>(Resolve(m.AssetId),m.Position)).ToArray();
                    if (basket && before.Any(a=>!active.TryGetValue(a.AssetId,out var item) || item.Reference(view.Stamp.LibraryId)!=a))
                        throw Error("RevisionConflict");
                    var members=OrderedMembers.Adjust(before,changes,command.Insert,basket);
                    revision=version+1;
                    next=basket? records with {Basket=members,BasketVersion=revision} :
                        records with {Favorites=members,FavoriteVersion=revision};
                    break;
                }
                case Edit.Save save:
                {
                    if (save.CatalogRev!=null && save.CatalogRev!=view.Stamp.CatalogRev ||
                        save.ScopeEpoch!=null && save.ScopeEpoch!=view.Stamp.ScopeEpoch) throw Error("ScopeChanged");
                    var previous=records.Scenes.SingleOrDefault(s=>s.Id==save.SceneId);
                    if (previous?.Collection==true) throw Error("NotVisible");
                    if ((previous?.Revision??0).ToString()!=save.ExpectedRev) throw Error("RevisionConflict");
                    if (save.Entries.Length is 0 or >512 || save.Entries.DistinctBy(e=>e.EntryId).Count()!=save.Entries.Length ||
                        save.Title.Length is 0 or >128 || save.Note.Length>2048) throw Error("InvalidInput");
                    revision=(previous?.Revision??0)+1;
                    var entries=save.Entries.Select(e=>
                    {
                        var old=previous?.Choices.FirstOrDefault(a=>a.Id==e.EntryId);
                        AssetReference? asset=e.AssetId==null ? old?.Asset : Resolve(e.AssetId);
                        if (old!=null && old.Asset!=asset) throw Error("RevisionConflict");
                        if (e.Chosen && (asset==null || e.AssetId==null)) throw Error("NotVisible");
                        return new SelectionEntry(e.EntryId,asset,e.Chosen,e.Note);
                    }).ToArray();
                    var item=new SceneRecord(save.SceneId,save.Title,save.Note,revision,entries);
                    next=records with {Scenes=records.Scenes.Where(s=>s.Id!=save.SceneId).Append(item).ToArray()};
                    accepted=entries.Where(e=>e.Chosen).Select(e=>e.Asset!.Value.AssetId).ToArray();
                    break;
                }
                case Edit.Annotations change:
                {
                    var notes=store.Notes();
                    if (change.ScopeEpoch!=view.Stamp.ScopeEpoch || change.CatalogRev!=view.Stamp.CatalogRev ||
                        change.Revision!=notes.Version.ToString()) throw Error("RevisionConflict");
                    var rows=notes.Notes.ToDictionary(n=>n.Asset);
                    bool composition=false;
                    foreach(var n in change.Items)
                    {
                        if(n.Note?.Length>2048 || n.Form is not (null or "whole" or "part" or "group" or "unknown"))
                            throw Error("InvalidInput");
                        var asset=Resolve(n.AssetId);
                        var original=rows.GetValueOrDefault(asset)?.Form??active[n.AssetId].Form;
                        var form=n.Form??original;
                        composition|=form!=original;
                        rows[asset]=new Annotation(asset,n.Note??"",form);
                    }
                    var receipt=store.Annotate(view.Stamp,new(notes.Version+1,rows.Values.ToArray()),composition,operation,digest);
                    return Task.FromResult(OutcomeOf(receipt));
                }
                default: throw Error("CapabilityDenied");
            }
            return Task.FromResult(OutcomeOf(store.Save(view.Stamp,records,next,revision,accepted,operation,digest)));
        }
        catch (ReadFailure e) { throw Map(e); }
    }

    public Task<Outcome> LookupAsync(string operation,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Shared?.Previous(scope.Browsable(ct),operation,"") is {} found) return Task.FromResult(found);
        return Task.FromResult(OutcomeOf(store.Find(operation,null)??throw Error("NotVisible")));
    }
}
