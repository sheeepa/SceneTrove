using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using static SceneTrove.ApplicationContracts.StudioOutput;

namespace SceneTrove.Presentation.Shell;

// Window-owned effects are deliberately narrow. They cannot resolve a client or issue grants.
public sealed record WindowEffects(Func<CancellationToken,Task<int>> VerifyInstall,
    Func<(long? Limit,long? Cached)> Cache,Action<int> SetLimit,Action Trim,Func<bool,Task> Language);

public sealed class SessionActions(StudioShell shell,WindowEffects effects)
{
    readonly Dictionary<(string Kind,string Key),string> tokens=[];
    string Token(string kind,string key)
    {
        if(tokens.TryGetValue((kind,key),out var id))return id;
        if(tokens.Count>=4096)throw new ReadFailure("over_budget");
        return tokens[(kind,key)]=Guid.NewGuid().ToString("N");
    }
    string Key(string kind,string? id)=>tokens.FirstOrDefault(t=>t.Key.Kind==kind && t.Value==id)
        .Key.Key??throw Denied();
    (string Token,SceneTrove.Presentation.RecoveryInfo Step,AssetReference[] Targets)? localUndo;
    ReadReply Remember(Outcome outcome,StudioRequest w)
    {
        if(!outcome.Changed || shell.Desk.MostRecent is not {} step || shell.Desk.LastWasCondition)
            return Data(new {applied=outcome.Changed});
        localUndo=(Guid.NewGuid().ToString("N"),step,w.Items);
        return Data(new {applied=true,undo_id=localUndo.Value.Token});
    }

    public async Task<ReadReply> RunAsync(StudioRequest w,CancellationToken ct)
    {
        var desk=shell.Desk;
        if(!w.Action.Session || !desk.Online || shell.LibraryId!=w.Stamp.LibraryId)throw Denied();
        await w.Check(ct);
        var o=w.Options;
        var ids=w.Items.Select(a=>a.AssetId).ToArray();
        switch(w.Action.Key)
        {
            case "files":
                var (found,total)=await desk.ReadFilesAsync(w.Packs.Select(p=>new PackScope(p.PackId,p.Generation,"")).ToArray(),
                    o.Text??"",o.Offset??0,ct);
                var files=new List<object>();
                foreach(var entry in found)
                    files.Add(new {name=Safe(entry.Name),entry.Kind,entry.Form,
                        member=await w.Expose(new(shell.LibraryId,entry.AssetId,entry.Rev),ct)});
                int end=(o.Offset??0)+files.Count;
                return Data(new {items=files,next_offset=end<total?end:(int?)null});
            case "compare":
                var compared=new List<object>();
                foreach(var item in w.Items)
                {
                    var (a,facts)=await desk.ComparisonAsync(item.AssetId,item.Revision,ct);
                    compared.Add(new {name=Safe(a.Name),a.Kind,a.Form,a.HeightMm,a.Components,a.Attributes,
                        facts?.XyzMm,facts?.Triangles,facts?.Slots,facts?.Lods});
                }
                return Data(new {items=compared});
            case "presets":
                return Page((await desk.ValidatorsAsync()).Select(p=>new {p.Id,p.Enabled,p.Default,p.Version,
                    rules=p.Info?.Rules}),o);
            case "validate":
                var validator=(await desk.ValidatorsAsync()).SingleOrDefault(x=>x.Enabled && x.Id==Text(o.Id))??throw Denied();
                var checks=await (shell.Sheets??throw Denied()).ReviewQualityAsync(validator.Id,validator.Generation,w.Items,ct);
                return Data(new {items=checks.Items.Select(x=>new {name=Safe(x.Name),x.Format,x.Results,x.Bytes,
                    x.TextureCount,x.Findings})});
            case "scenes":case "scene":case "favorites":
                return await SelectionAsync(w,ct);
            case "favorite":
                await desk.SyncDeskAsync();
                await w.Check(ct);
                return Remember(await desk.ChangeMembersAsync(true,o.Enabled??throw Invalid(),ids),w);
            case "undo":
                await w.Check(ct);
                if(localUndo is not {} previous || previous.Token!=o.Id ||
                    !ReferenceEquals(desk.MostRecent,previous.Step) || !w.Items.SequenceEqual(previous.Targets))throw Denied();
                if(!await desk.UndoAsync())throw Denied();
                localUndo=null;
                return Done();
            case "notes":
                if(o.Text==null && o.Form==null)throw Invalid();
                var batch=await desk.PrepareNotesAsync(ids);
                await w.Check(ct);
                return Remember(await desk.ChangeNotesAsync(batch,o.Text,o.Form,o.Text==null),w);
            case "save_scene":case "edit_scene":
                if(o.Choices!=null && o.Choices.Length!=ids.Length || o.Notes!=null && o.Notes.Length!=ids.Length)
                    throw Invalid();
                await desk.SyncDeskAsync();
                Scene? prior=null;
                if(w.Action.Key=="edit_scene")
                {
                    var sceneId=Key("scene",o.Id);
                    prior=desk.Desk?.Scenes.SingleOrDefault(s=>s.SceneId==sceneId)??throw Denied();
                    if(prior.ProjectFile || !prior.Entries.Select(x=>x.AssetId).SequenceEqual(ids))throw Denied();
                }
                var entries=ids.Select((asset,i)=>new Choice(prior?.Entries[i].EntryId??Guid.NewGuid().ToString("N"),
                    asset,o.Choices?[i]??prior?.Entries[i].Chosen??true,o.Notes?[i]??prior?.Entries[i].Note??"")).ToArray();
                await w.Check(ct);
                var saved=await shell.Selection.SaveAsync(Text(o.Name),o.Text??prior?.Note??"",entries,prior);
                return Data(new {id=Token("scene",saved.SceneId),applied=true});
            case "verify_install":
                return Data(new {verified=await effects.VerifyInstall(ct)});
            case "create_preset":
                var (preview,document)=await desk.PreparePresetAsync(Text(o.Name),o.Rules??throw Invalid());
                if((await desk.ValidatorsAsync()).Any(x=>x.Id==preview.Id))throw Denied();
                await w.Check(ct);
                await desk.AddDocumentAsync(preview,"0",document);
                return Data(new {applied=true,id=preview.Id});
            case "storage":
                var sizes=desk.Storage()??throw Denied();
                return Data(new {catalog=sizes.Catalog,derived=sizes.Derived,free=sizes.Free,
                    preview_limit=effects.Cache().Limit,cached=effects.Cache().Cached});
            case "backups":
                var backup=desk.Backups?.Status()??throw Denied();
                return Data(new {backup.Keep,backup.LastDay,warning=backup.Warning!=null});
            case "health":
                var health=await desk.HealthAsync();
                return Data(new {sources=health.Where(h=>w.Packs.Any(p=>p.SourceId==h.SourceId))
                    .Select(h=>new {source=Token("source",h.SourceId),h.Discovered,h.Visible,h.Matched,h.Previews,
                        h.Selectable,h.Unknown,h.Stale,h.Absent,h.Skipped,h.Conflict,h.Pending,h.Unresolved})});
            case "tasks":
                var task=shell.Jobs==null?null:await shell.Jobs.InspectAsync(ct);
                return Data(new {paused=shell.BackgroundPaused,scanning=desk.Scanning,pace=(int)desk.Pace,
                    pending=(await shell.PendingAsync(false)).Sum(x=>x.Count),saving=desk.Saving,
                    index=task?.State,task?.Progress,task?.Attempts});
            case "background":
                if(o.Enabled??throw Invalid())await shell.ContinueBackgroundAsync();
                else await shell.HoldBackgroundAsync();
                break;
            case "pause_scan":
                if(!desk.Scanning)throw Denied();
                desk.PauseScan();
                break;
            case "cancel_task":
                if(!shell.Tasks.Busy)throw Denied();
                shell.Tasks.Cancel();
                break;
            case "scan_pace":
                desk.Pace=o.Value is >=0 and <=2?(ScanPace)o.Value.Value:throw Invalid();
                break;
            case "cache_limit":
                if(o.Value is not (32 or 80 or 128))throw Invalid();
                effects.SetLimit(o.Value.Value);
                break;
            case "release_previews":
                effects.Trim();
                break;
            case "preset_state":
                if(o.Name is not ("enable" or "disable" or "default" or "unset"))throw Invalid();
                var check=(await desk.ValidatorsAsync()).SingleOrDefault(p=>p.Id==o.Id)??throw Denied();
                await w.Check(ct);
                await desk.SetExtensionAsync(check.Id,check.Generation,o.Name);
                break;
            case "language":
                if(o.Name is not ("zh" or "en"))throw Invalid();
                await effects.Language(o.Name=="en");
                break;
            default:throw Invalid();
        }
        return Done();
    }

    async Task<ReadReply> SelectionAsync(StudioRequest w,CancellationToken ct)
    {
        var desk=shell.Desk;
        await desk.SyncDeskAsync();
        var state=desk.Desk??throw Denied();
        async Task<Asset?> Visible(string? id)
        {
            if(id==null)return null;
            var item=(await desk.ResolveAsync(id))?.Asset;
            if(item==null)return null;
            var pack=await desk.PackOfAsync(item);
            return pack!=null && w.Packs.Contains(new PackKey(item.SourceId,pack.PackId,pack.Generation))?item:null;
        }
        var rows=new List<object>();
        int skip=w.Options.Offset??0;
        if(w.Action.Key=="favorites")
        {
            foreach(var id in state.Favorites)
            {
                ct.ThrowIfCancellationRequested();
                if(await Visible(id) is not {} item || skip-->0)continue;
                rows.Add(new {member=await w.Expose(new(shell.LibraryId,item.AssetId,item.Rev),ct),name=Safe(item.Name)});
                if(rows.Count==25)break;
            }
        }
        else foreach(var scene in state.Scenes)
        {
            if(w.Action.Key=="scene" && scene.SceneId!=Key("scene",w.Options.Id))continue;
            if(scene.Entries.Length==0)continue;
            var items=new List<Asset>();
            foreach(var entry in scene.Entries)
            {
                ct.ThrowIfCancellationRequested();
                if(await Visible(entry.AssetId) is not {} item)break;
                items.Add(item);
            }
            if(items.Count!=scene.Entries.Length)continue;
            if(w.Action.Key=="scenes")
            {
                if(skip-->0)continue;
                rows.Add(new {id=Token("scene",scene.SceneId),title=Safe(scene.Title),count=items.Count});
                if(rows.Count==25)break;
            }
            else
            {
                foreach(var (asset,choice) in items.Zip(scene.Entries).Skip(skip).Take(25))
                    rows.Add(new {member=await w.Expose(new(shell.LibraryId,asset.AssetId,asset.Rev),ct),
                        choice.Chosen,note=Safe(choice.Note)});
                break;
            }
        }
        return Data(new {items=rows.Take(24),next_offset=rows.Count>24?(w.Options.Offset??0)+24:(int?)null});
    }
}
