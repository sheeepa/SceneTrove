using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Adapters.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using SceneTrove.UseCases;

namespace SceneTrove.StudioHost;

internal sealed partial class ApplicationBasket : IApprovedBaskets
{
    public ClientIdentity[] Owners(CatalogStamp stamp)
    {
        if (scope.Stamp!=stamp) throw new ReadFailure("stale_snapshot");
        return store.Owners(stamp.LibraryId).Select(o=>new ClientIdentity(o.Id,o.Label)).ToArray();
    }

    public IClientBasket Bind(EditOwner owner,string range,IReadScope grant,bool saveCollection)
    {
        if (!grant.Restricted || !Key(owner.Id)) throw new ReadFailure("not_available");
        return new Scoped(this,owner,range,grant,saveCollection);
    }

    static string Hash<T>(T data)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));
    static bool Key(string? text)=>text is {Length:32} && text.All(char.IsAsciiHexDigitLower) &&
        Guid.TryParseExact(text,"N",out var value) && value!=Guid.Empty;

    sealed class Scoped(ApplicationBasket app,EditOwner owner,string range,IReadScope grant,bool saveCollection) : IClientBasket
    {
        public bool SaveCollection=>saveCollection;
        sealed record Review(BasketOperation Action,CatalogStamp Stamp,long Version,bool Insert,BasketDelta[] Delta,long Until);
        readonly Dictionary<string,Review> plans=new(StringComparer.Ordinal);
        readonly Lock gate=new();

        void Check(CatalogStamp stamp,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            grant.Check(stamp);
            if (app.scope.Stamp!=stamp) throw new ReadFailure("stale_snapshot");
        }

        Dictionary<AssetReference,StoredAsset> Visible(CatalogStamp stamp,CancellationToken ct)
        {
            Check(stamp,ct);
            var view=app.scope.Browsable(ct);
            var packs=view.Packs.Where(p=>!p.Hidden && grant.Allowed.Contains(new PackKey(p.SourceId,p.Id,p.Generation.ToString())))
                .Select(p=>p.Id).ToHashSet();
            if (view.Stamp!=stamp || packs.Count!=grant.Allowed.Count) throw new ReadFailure("not_available");
            return view.Assets.Where(a=>packs.Contains(a.PackId)).ToDictionary(a=>a.Reference(stamp.LibraryId));
        }

        public BasketSlice Read(CatalogStamp stamp,CancellationToken ct)
        {
            var visible=Visible(stamp,ct);
            var state=app.store.State();
            var rows=state.Items.Where(visible.ContainsKey).Select(a=>new BasketRow(a,visible[a].Name,visible[a].Kind)).ToArray();
            Check(stamp,ct);
            return new(state.Version,rows);
        }

        public BasketResult Change(ReadCall call,AssetReference? asset,CatalogStamp stamp,CancellationToken ct)
        {
            var id=call.RequestId;
            bool save=call.Change=="save";
            var title=call.DisplayName?.Trim().Normalize();
            if (save && !SaveCollection) throw new ReadFailure("not_available");
            if (call.Tool!="selection_basket" || call.Action is not ("preview" or "apply" or "status") ||
                call.Change is not ("add" or "remove" or "clear" or "undo" or "save") ||
                (save?title is not {Length:>0 and <=128} || title.Any(char.IsControl):title!=null) ||
                (call.Change is "add" or "remove")!=asset.HasValue || id==null || !Key(id) ||
                call.Cursor!=null || call.Limit!=null || (call.Action=="apply"?!Key(call.PlanId):call.PlanId!=null) ||
                (call.Change=="undo" ? !Key(call.UndoOf) || id==call.UndoOf:call.UndoOf!=null))
                throw new ReadFailure("invalid_input");
            lock (gate)
            {
                var visible=Visible(stamp,ct).Keys.ToHashSet();
                if(asset is {} target && !visible.Contains(target)) throw new ReadFailure("not_available");
                var input=Hash(new {asset,call.Change,call.UndoOf,title});
                const string action="selection_collection";
                if(app.session.Documents.FindEdit(stamp,owner.Id,range,action,id) is {} collection)
                {
                    if (!SaveCollection || !save) throw new ReadFailure("not_available");
                    if (collection.Digest!=input || call.Action=="apply" && collection.Operation!=call.PlanId)
                        throw new ReadFailure("operation_mismatch");
                    var saved=app.session.Selections.Get().Scenes.SingleOrDefault(s=>s.Id==collection.Operation && s.Collection);
                    if (saved==null || saved.Choices.Any(c=>c.Asset==null || !visible.Contains(c.Asset.Value)))
                        throw new ReadFailure("not_available");
                    Check(stamp,ct);
                    return new("saved",id,saved.Choices.Length);
                }
                BasketOperation Request(string key,string digest,string plan)=>new(stamp.LibraryId,owner.Id,owner.Label,range,key,digest,plan);
                BasketChange? Prior(BasketOperation request)
                {
                    var result=app.store.Find(request);
                    if (result!=null && result.Members.Any(m=>!visible.Contains(m.Asset))) throw new ReadFailure("not_available");
                    Check(stamp,ct);
                    return result;
                }
                BasketResult Reply(BasketChange result)=>new(call.Change=="undo"?"undone":"applied",id,result.Members.Length);
                if (Prior(Request(id,input,call.PlanId??"")) is {} done) return Reply(done);
                if(call.Action=="status") throw new ReadFailure("not_available");
                var state=app.store.State();
                if (plans.TryGetValue(id,out var pending))
                {
                    if (pending.Action.Input!=input) throw new ReadFailure("operation_mismatch");
                    if (pending.Stamp!=stamp || pending.Version!=state.Version || pending.Until<=Environment.TickCount64)
                    {
                        plans.Remove(id);
                        throw new ReadFailure("stale_snapshot");
                    }
                }
                if (call.Action=="apply")
                {
                    if (pending==null || pending.Action.Plan!=call.PlanId) throw new ReadFailure("stale_snapshot");
                    if (save)
                    {
                        var members=pending.Delta.Select(d=>d.Asset).ToArray();
                        if(!members.SequenceEqual(state.Items.Where(visible.Contains))) throw new ReadFailure("stale_snapshot");
                        var receipt=new EditReceipt(owner,range,action,id,input,members[0],pending.Action.Plan,1,false);
                        void Guard(CatalogStamp current)
                        {
                            grant.Check(current);
                            ct.ThrowIfCancellationRequested();
                            if (current!=stamp) throw new ReadFailure("stale_snapshot");
                        }
                        void BeforeSave()
                        {
                            Check(stamp,ct);
                            if (app.store.Version!=state.Version) throw new ReadFailure("stale_snapshot");
                        }
                        app.Save(stamp,title!,members,receipt.Operation,input,BeforeSave,new(receipt,Guard),ct);
                        plans.Remove(id);
                        return new("saved",id,members.Length);
                    }
                    var next=Adjust(state,visible,pending.Delta,pending.Insert);
                    var saved=app.store.Apply(pending.Action,state,next,pending.Insert,pending.Delta,()=>Check(stamp,ct));
                    plans.Remove(id);
                    return Reply(saved);
                }
                if (pending==null)
                {
                    var local=state.Items.Where(visible.Contains).Select((a,i)=>new BasketDelta(a,i)).ToArray();
                    bool insert=call.Change=="add";
                    BasketDelta[] delta;
                    if(call.Change=="undo")
                    {
                        var old=Prior(Request(call.UndoOf!,"",""))??throw new ReadFailure("not_available");
                        if(old.Version!=state.Version) throw new ReadFailure("stale_snapshot");
                        delta=old.Members;
                        insert=!old.Insert;
                    }
                    else if (call.Change=="add") delta=[new(asset!.Value,local.Length)];
                    else delta=local.Where(d=>save || call.Change=="clear" || d.Asset==asset).ToArray();
                    if (delta.Length==0) throw new ReadFailure("not_available");
                    _=Adjust(state,visible,delta,insert);
                    Check(stamp,ct);
                    if(plans.Count>=16) plans.Remove(plans.First().Key);
                    pending=new(Request(id,input,Guid.NewGuid().ToString("N")),stamp,state.Version,insert,delta,
                        Environment.TickCount64+300000);
                    plans.Add(id,pending);
                }
                return new("planned",id,pending.Delta.Length,pending.Action.Plan);
            }
        }
    }
}
