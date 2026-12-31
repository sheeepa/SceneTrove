using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    [ObservableProperty] public partial SourceItem[] Sources { get; private set; }=[];
    public Task ResumeSourceAsync(SourceItem item)
    {
        var current=Sources.FirstOrDefault(s=>s.SourceId==item.SourceId);
        if(current==null || current.State!="active" || current.Revision!=item.Revision || current.Phase!=item.Phase)
            throw new CoreError("RevisionConflict",TextOf("来源已变化，请重新打开任务中心。"));
        return current.NeedsDetails?CompleteDetailsAsync([current.SourceId]):ScanAsync(current.SourceId);
    }
    public Task CompleteDetailsAsync(IEnumerable<string> sourceIds)=>ProcessAsync(sourceIds,false);
    public Task ScanAsync(string sourceId)=>ProcessAsync([sourceId],true);

    public async Task<bool> DetectChangesAsync()
    {
        if(!Local || (ports?.Packs ?? client as IPacks) is not IPacks || !Sources.Any(s=>s.State=="active") ||
            Scanning || BackingUp || Saving || ChangingProvider || PendingOperation!=null ||
            ObservedIndex is {Running:true})return false;
        var generation=sessionEpoch;
        var signal=await Packs.CheckChangesAsync(lifetime.Token);
        if(signal.SourceId==null || signal.Ticket==null || generation!=sessionEpoch || !Local)return false;
        var item=Sources.FirstOrDefault(s=>s.SourceId==signal.SourceId);
        if(item?.Revision!=signal.Revision){await LoadSourcesAsync();return false;}
        if(item is not {State:"active",Phase:"complete",CanContinue:false} || Scanning || BackingUp)return false;
        try
        {
            await ProcessAsync([item.SourceId],true,signal.Ticket);
            return generation==sessionEpoch && Local;
        }
        catch(CoreError e) when(e.Code is "RevisionConflict" or "Busy" or "ScopeChanged")
        {
            await LoadSourcesAsync();
            return false;
        }
    }

    async Task ProcessAsync(IEnumerable<string> ids,bool discover,string? ticket=null)
    {
        if(!Local)return;
        if(Scanning || BackingUp){Notify(TextOf("已有处理任务，请稍候。"));return;}
        var targets=ids.Distinct().Select(key=>Sources.Single(s=>s.SourceId==key)).ToArray();
        if(targets.Length==0)return;
        var generation=sessionEpoch;
        var service=Library;
        var op=Guid.NewGuid().ToString("N");
        bool Valid()=>generation==sessionEpoch && Local && !disposed;
        bool completed=false;
        ScanProgress? p=null;
        int parsed=0,previews=0,images=0;
        var first=new BatchView(op,targets[0].SourceId,discover?ScanPart.Files:ScanPart.Packages);
        activity.Begin(first);
        ScanningChanged(true);
        try
        {
            foreach(var item in targets)
            {
                if(item.State!="active" || (!discover && item.Phase!="complete"))continue;
                var id=item.SourceId;
                if (ports!=null && id!=targets[0].SourceId) op=Guid.NewGuid().ToString("N");
                var source=item;
                if(discover)
                {
                    p=ticket==null?await service.StartScanAsync(item,op,lifetime.Token):
                        await Packs.ScanChangesAsync(item,op,ticket,lifetime.Token);
                    if(p.SourceId!=id || p.Operation!=op)throw new InvalidDataException();
                    bool shown=false;
                    while(p.Phase=="scanning" && Valid())
                    {
                        p=await service.PublishNextAsync(p,PauseRequested,lifetime.Token);
                        if(!Valid())return;
                        if(p.SourceId!=id || p.Operation!=op)throw new InvalidDataException();
                        activity.Progress(new(op,id,ScanPart.Files,p.Seen,null,p.Updated,p.Blocked));
                        if(!shown && p.Updated>0)
                        {
                            shown=true;
                            await RefreshAsync(false);
                        }
                        await YieldBatchAsync();
                    }
                    if(!Valid())return;
                    if(p.Phase!="complete" || PauseRequested)break;
                    await LoadSourcesAsync();
                    source=Sources.Single(s=>s.SourceId==id);
                    if(source.Revision!=p.Revision || source.State!="active")throw new CoreError("ScopeChanged",TextOf("来源已变化，请重新打开任务中心。"));
                }
                if(!Valid() || PauseRequested)break;
                var metadata=source.Files-source.PendingPackages;
                var pictures=source.Files-source.PendingPreviews;
                activity.Progress(new(op,id,ScanPart.Packages,metadata,source.Files));
                while(!PauseRequested && Valid())
                {
                    var batch=await service.ParseAsync(id,source.Revision,lifetime.Token);
                    if(!Valid())return;
                    if(batch.Completed==0)break;
                    parsed+=batch.Completed;metadata+=batch.Completed;
                    previews+=batch.Previews;images+=batch.Images;pictures+=batch.Previews;
                    activity.Progress(new(op,id,ScanPart.Packages,metadata,source.Files));
                    if(parsed==batch.Completed && Page?.Total==0)await RefreshAsync(false);
                    await YieldBatchAsync();
                }
                if(!Valid() || PauseRequested)break;
                activity.Progress(new(op,id,ScanPart.Pictures,pictures,source.Files));
                while(!PauseRequested && Valid())
                {
                    var batch=await service.EnrichAsync(id,source.Revision,lifetime.Token);
                    if(!Valid())return;
                    if(batch.Completed==0)break;
                    previews+=batch.Completed;images+=batch.Images;pictures+=batch.Completed;
                    activity.Progress(new(op,id,ScanPart.Pictures,pictures,source.Files,images));
                    if(previews==batch.Completed && images>0)await RefreshAsync(false);
                    await YieldBatchAsync();
                }
                if(!Valid() || PauseRequested)break;
            }
            if(!Valid())return;
            activity.Progress(new(op,ScanSource,ScanPart.Finishing));
            await PollAsync();
            await LoadSourcesAsync();
            if(!Valid())return;
            await RefreshAsync(false);
            await LoadTreeAsync();
            await SyncDeskAsync();
            completed=targets.All(target=>Sources.Any(s=>s.SourceId==target.SourceId &&
                s.State=="active" && s.Phase=="complete" && !s.CanContinue));
            var result=completed?TextOf("扫描完成"):TextOf("已暂停，已完成的批次已保存");
            Notify(p!=null?Phrase($"{result}   ·   {p.Seen} 项，更新 {p.Updated}，跳过 {p.Blocked}，新增 {images} 张预览"):
                Phrase($"{result}   ·   类型 {parsed:N0} 份，图像 {previews:N0} 份"));
        }
        catch(Exception error)
        {
            activity.Failure(error is CoreError problem?problem.Message:TextOf("没有取得完整回执。请先核对来源状态。"));
            throw;
        }
        finally
        {
            if(p is {Phase:"scanning"})
            {
                try
                {
                    var saved=await service.AdvanceAsync(p,true,CancellationToken.None);
                    if(saved.Phase=="scanning" && saved.Step!=p.Step && saved.Operation==p.Operation)
                        await service.AdvanceAsync(saved,true,CancellationToken.None);
                }
                catch(Exception){Notify(TextOf("未能核实扫描状态，重开后请从来源列表核对。"));}
            }
            if(!completed && Valid())
            {
                try{await LoadSourcesAsync();}
                catch(Exception){activity.Failure(TextOf("没有取得完整回执。请先核对来源状态。"));}
            }
            ScanningChanged(false,completed);
            activity.End();
        }
        if(completed)await AdvanceAutomaticAsync();
    }
    public Task<LocalBackup> BackupAsync()=>BackupAsync(null);

    public async Task<LocalBackup> BackupAsync(string? parent)
    {
        if(BackingUp || Scanning)throw new CoreError("Busy",TextOf("请等当前任务完成后再备份。"));
        var op=Guid.NewGuid().ToString("N");
        try
        {
            activity.SetBackup(op);
            Notify(TextOf("正在备份独立资料库，请保持窗口开启。"));
            var result=parent==null?await Library.BackupAsync(op,lifetime.Token):
                await (Backups??throw new InvalidOperationException()).CreateAtAsync(parent,op,lifetime.Token);
            if(result.Folder!=op || !long.TryParse(result.Bytes,out var size) || size<=0)
                throw new InvalidDataException();
            Notify(parent==null?Phrase($"备份完成   ·   LibraryData / Backups / {op}   ·   {size/1048576d:0.0} MiB"):
                TextOf("备份完成")+"   ·   "+Path.Combine(parent,op));
            return result;
        }
        finally {activity.SetBackup(null);}
    }
    public async Task SetSourceAsync(SourceItem item,bool enabled)
    {
        if(Scanning || PendingOperation!=null)throw new CoreError("Busy",TextOf("请等当前操作核对完成。"));
        var generation=sessionEpoch;
        var op=Guid.NewGuid().ToString("N");
        await Library.SetSourceAsync(item,enabled,op,lifetime.Token);
        if(generation!=sessionEpoch || !Local)return;
        // Leave a source-specific filter before refreshing the revoked scope.
        if(!enabled)await SearchAsync(new("",[]),false);
        await PollAsync();
        await LoadSourcesAsync();
        if(enabled)await ScanAsync(item.SourceId);
        else
        {
            Notify(TextOf("已解除链接。原件与已保存的选材记录均保留。"));
            Intelligence?.Index.Queue(true);
            await AdvanceAutomaticAsync();
        }
    }
    public async Task<SourceHealth[]> HealthAsync()
    {
        if(!Local)return [];
        var generation=sessionEpoch;
        var items=new List<SourceHealth>();
        var serial=++activity.InventorySerial;
        var snapshot=await Library.SourcesAsync(lifetime.Token);
        foreach(var source in snapshot.Items.Where(s=>s.State=="active"))
        {
            var h=await Library.HealthAsync(source.SourceId,lifetime.Token);
            if(generation!=sessionEpoch || !Local || h.SourceId!=source.SourceId ||
                h.ScopeEpoch!=Page?.ScopeEpoch || h.CatalogRev!=snapshot.CatalogRev)
                throw new CoreError("ScopeChanged",TextOf("来源正在更新，请稍后重新检查。"));
            items.Add(h);
        }
        activity.Publish(serial,snapshot.Items);
        return items.ToArray();
    }
    public string LabelFor(string id)
    {
        var item=Sources.FirstOrDefault(s=>s.SourceId==id);
        if(item==null)return SourceName(id);
        var peers=Sources.Where(s=>s.Name.Equals(item.Name,StringComparison.OrdinalIgnoreCase)).ToArray();
        var label=(peers.Length>1 || item.Layout=="content") && item.Parent.Length>0?
            $"{item.Parent} / {item.Name}":item.Name;
        return peers.Count(s=>s.Parent.Equals(item.Parent,StringComparison.OrdinalIgnoreCase))>1?
            $"{label} · {item.SourceId[^6..]}":label;
    }
    ILibrary Library => Local && (ports?.Sources ?? client as ILibrary) is ILibrary service ? service :
        throw new InvalidOperationException(TextOf("当前通道不能管理来源"));
    [ObservableProperty] public partial PackageInfo? Package { get; private set; }
    public async Task<PackageInfo?> InspectPackageAsync(Asset a)
    {
        if(!Local)return null;
        var generation=sessionEpoch;
        var scope=Page?.ScopeEpoch;
        try
        {
            var package=await Library.PackageAsync(a.AssetId,lifetime.Token);
            if(sessionEpoch==generation && scope==Page?.ScopeEpoch && package.Revision==a.Rev)
                return package;
        }
        catch(CoreError e) when(e.Code=="NotVisible"){}
        return null;
    }
    public static string GeometryText(PackageInfo p)
    {
        static string Number(uint? n)=>n?.ToString("N0")??TextOf("未知");
        static string Axis(int? n)=>n.HasValue?$"{n.Value/1000m:0.###}":TextOf("未知");
        var axes=string.Join(" × ",p.XyzMm.Select(Axis));
        if(p.Representation is {} r)return FormatDescription(p,r,axes);
        return Phrase($"包内近似尺寸  X / Y / Z  (m)\n{axes}\n三角形  {Number(p.Triangles)}\nLOD  {Number(p.Lods)}    材质槽  {Number(p.Slots)}");
    }
    public async Task LoadSourcesAsync()
    {
        if(!Local) return;
        long generation=sessionEpoch;
        var serial=++activity.InventorySerial;
        var next=await Library.SourcesAsync(lifetime.Token);
        if(generation==sessionEpoch && Local)activity.Publish(serial,next.Items);
    }
    public async Task<RootCheck> CheckSourceAsync(string path)
    {
        long generation=sessionEpoch;
        var item=await Library.CheckAsync(path,lifetime.Token);
        if(generation!=sessionEpoch || !Local)throw new OperationCanceledException();
        return item;
    }
    public Task CancelSourceAsync(RootCheck preview) =>
        Local ? Library.CancelAsync(preview.Ticket,lifetime.Token) : Task.CompletedTask;
    public async Task<string> LinkSourceAsync(RootCheck preview)
    {
        long generation=sessionEpoch;
        var linked=await Library.LinkAsync(preview.Ticket,lifetime.Token);
        if(generation!=sessionEpoch || !Local)throw new OperationCanceledException();
        await PollAsync();
        await LoadSourcesAsync();
        Notify(Phrase($"已链接 {preview.Name}，原件保留在原位。"));
        return linked.SourceId;
    }
}
