using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Search.Domain;
using SceneTrove.Modules.Metadata.Application;
using static SceneTrove.StudioHost.LibraryScope;

namespace SceneTrove.StudioHost;

// Adapts the desktop protocol while preserving one authorization snapshot per list.
internal sealed class CatalogQueries(LibraryScope scope, RootStore roots, CatalogStore store, SelectionStore decisions, DocumentStore documents)
    : IBrowse, IImages, IPositions, IDirectories
{
    sealed record Frozen(CatalogStamp Stamp, string Id, Asset[] Rows, int Unknown, int TooTall, long Created,
        AttributeChoices Choices,bool RefreshAvailable=false);
    readonly Dictionary<string,Frozen> lists=[];
    readonly Lock gate=new();
    (CatalogStamp Stamp,CatalogAttributes Value)? attributes;
    CatalogAttributes Attributes(Inventory view,string[]? packs,CancellationToken ct)
    {
        if(packs!=null) return new CatalogAttributes(scope,store,view,packs,ct);
        lock(gate) if(attributes is {} found && found.Stamp==view.Stamp) return found.Value;
        var value=new CatalogAttributes(scope,store,view,null,ct);
        lock(gate) attributes=(view.Stamp,value);
        return value;
    }

    public Task<Session> ConnectAsync(CancellationToken ct)
    {
        scope.PollPresence();
        var s=scope.Browsable(ct).Stamp;
        return Task.FromResult(new Session(Guid.NewGuid().ToString("N"),1,0,s.InstanceId,s.LibraryId,
            ["randomPage","localLibrary","localSearch","referenceSearch"],roots.Sequence.ToString(),s.ScopeEpoch,"managed1"));
    }

    public Task<CoreState> StateAsync(CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        var s=view.Stamp;
        return Task.FromResult(new CoreState(s.InstanceId,s.LibraryId,s.ScopeEpoch,s.CatalogRev,
            roots.Sequence.ToString(),view.Roots.Length,view.Assets.Length,0));
    }

    public Task<EventBatch> EventsAsync(string after,CancellationToken ct)
    {
        if (!long.TryParse(after,out long cursor)) throw Error("InvalidInput");
        scope.PollPresence();
        var view=scope.Browsable(ct);
        var slice=roots.Events(cursor);
        return Task.FromResult(new EventBatch(view.Stamp.InstanceId,slice.After.ToString(),slice.Reset,
            slice.Changes.Select(e=>new Change(e.Sequence.ToString(),e.Topic,e.Revision.ToString())).ToArray()));
    }

    static Asset Project(StoredAsset item,string? form,long? offline,AssetAttributes evidence)
    {
        string height=item.HeightMm==null ? "heightUnknown" : "heightKnown";
        return new(item.Id,item.SourceId,item.Revision.ToString(),item.Name,item.Kind,item.HeightMm,
            offline.HasValue?["offline",height]:[height],form??item.Form,item.Components,item.File.Key,item.Thumbnail,offline,evidence);
    }

    public Task<Detail> DetailAsync(string id,CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        var item=view.Assets.FirstOrDefault(a=>a.Id==id) ?? throw Error("NotVisible");
        var note=decisions.Notes().Notes.SingleOrDefault(n=>n.Asset==item.Reference(view.Stamp.LibraryId));
        var evidence=Attributes(view,null,ct).Get(item);
        scope.Verify(view.Stamp,ct);
        return Task.FromResult(new Detail(view.Stamp.InstanceId,Project(item,note?.Form,
            view.Roots.Single(r=>r.Id==item.SourceId && r.Linked) is {Online:false} cached?cached.LastCheckedUtc:null,evidence),[item.State],[]));
    }

    public Task<byte[]> ThumbnailAsync(Asset asset,CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        var current=view.Assets.FirstOrDefault(a=>a.Id==asset.AssetId && a.SourceId==asset.SourceId &&
            a.Revision.ToString()==asset.Rev) ?? throw Error("NotVisible");
        scope.CheckPreview(view,current);
        var image=current.Thumbnail==null?[]:store.Thumbnail(current.Thumbnail);
        if (current.Thumbnail!=null && Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image))!=current.Thumbnail)
            throw Error("NotVisible");
        scope.CheckPreview(view,current);
        scope.Verify(view.Stamp,ct);
        return Task.FromResult(image);
    }

    public Task<Page> OpenAsync(Search search,CancellationToken ct) => Task.Run<Page>(()=>
    {
        if (search.Description || search.Reference!=null || search.Without.Length!=0)
            throw Error("ProviderUnavailable");
        if (search.MaxWidthMm is <=0 || search.MaxHeightMm is <=0 || search.Pack!=null && search.Packs!=null || search.Packs is {Length:0 or >128})
            throw Error("InvalidInput");
        var view=scope.Browsable(ct);
        PackScope[]? chosen=search.Pack is {} pack?[pack]:search.Packs;
        if (chosen!=null && chosen.Any(x=>!view.Packs.Any(p=>p.Id==x.PackId && p.Generation.ToString()==x.Generation)))
            throw Error("ScopeChanged");
        var packs=chosen?.Select(p=>p.PackId).ToHashSet();
        var sources=search.SourceIds.ToHashSet();
        var allowed=search.Ids?.ToHashSet();
        var excluded=search.ExcludeIds?.ToHashSet();
        var query=new NameFilter("",search.Kind,search.MaxHeightMm,search.HeightExclusive,search.ExcludeParts);
        var notes=search.Name.Length==0?null:documents.SearchTerms(view.Stamp,ct);
        var products=notes==null?null:new PrimaryMembership(documents.ReadProducts(view.Stamp).Current,view,
            search.InputPacks?.ToHashSet());
        var vocabulary=notes==null?null:new VocabularyIndex(VocabularyIndex.Active(documents.ReadVocabulary(view.Stamp)));
        bool Matches(string? text)=>text?.Contains(search.Name,StringComparison.OrdinalIgnoreCase)==true;
        bool Label(string original)
        {
            string path=vocabulary!.Resolve(false,original);
            return Matches(path) || vocabulary.Aliases(path).Any(Matches);
        }
        var forms=decisions.Notes().Notes.ToDictionary(x=>x.Asset,x=>x.Form);
        var offline=view.Roots.Where(r=>!r.Online).ToDictionary(r=>r.Id,r=>(long?)r.LastCheckedUtc);
        var values=Attributes(view,search.InputPacks,ct);
        var rows=new List<Asset>();
        var checkedFiles=new Dictionary<string,bool>();
        int tall=0,unknown=0;
        foreach(var entry in view.Assets)
        {
            ct.ThrowIfCancellationRequested();
            if (search.ObjectsOnly && !entry.Entry || packs!=null && !packs.Contains(entry.PackId) ||
                sources.Count!=0 && !sources.Contains(entry.SourceId) ||
                allowed!=null && !allowed.Contains(entry.Id) || excluded?.Contains(entry.Id)==true ||
                search.Folder!=null && !entry.File.Key.StartsWith(search.Folder,StringComparison.Ordinal)) continue;
            var reference=entry.Reference(view.Stamp.LibraryId);
            var form=forms.GetValueOrDefault(reference)??entry.Form;
            var note=notes?.GetValueOrDefault(reference);
            var reasons=new List<string>();
            if(search.Name.Length>0)
            {
                if (Matches(entry.Name) || Matches(SceneTrove.Modules.Catalog.Domain.CatalogPaths.Leaf(entry.File.Key)))
                    reasons.Add("name");
                else if (search.MatchRelativePath && Matches(entry.File.Key)) reasons.Add("relative_path");
                if (Matches(note?.Title)) reasons.Add("title");
                if (note!=null && (note.Tags.Any(Label) || note.Aliases.Any(Matches))) reasons.Add("tag");
                if (note?.Category is {} category && Matches(vocabulary!.Resolve(true,category)))reasons.Add("category");
                if (Matches(note?.Description))reasons.Add("description");
                var common=products!.Resolve(entry,[],note?.Description,note?.ManualDescription==true);
                if(Matches(common.Profile?.Name))reasons.Add("product");
                if(common.Tags.Any(Label))reasons.Add("common_tag");
                if(note?.Description==null && Matches(common.Description))reasons.Add("common_description");
                if (reasons.Count==0) continue;
            }
            switch(query.Match(entry.Name,entry.File.Key,entry.Kind,form,entry.HeightMm))
            {
                case Visibility.Included:
                    if (search.Kind!=null) reasons.Add("kind");
                    if (search.MaxHeightMm!=null) reasons.Add("height_mm");
                    var measured=values.Get(entry,checkedFiles,search.IncludeColors || search.MainColor!=null);
                    if (search.MaxWidthMm<measured.WidthMm ||
                        search.FileFormat!=null && measured.Format!=null && search.FileFormat!=measured.Format ||
                        search.MainColor!=null && measured.MainColor!=null && search.MainColor!=measured.MainColor) break;
                    if (search.MaxWidthMm.HasValue && !measured.WidthMm.HasValue ||
                        search.MainColor!=null && measured.MainColor==null || search.FileFormat!=null && measured.Format==null)
                    { unknown++; break; }
                    if(search.MaxWidthMm!=null) reasons.Add("width_mm");
                    if(search.MainColor!=null) reasons.Add("color");
                    if(search.FileFormat!=null) reasons.Add("format");
                    var item=Project(entry,form,offline.GetValueOrDefault(entry.SourceId),measured);
                    rows.Add(item with {Reason=[..item.Reason,..reasons]});
                    break;
                case Visibility.Unknown: unknown++; break;
                case Visibility.TooTall: tall++; break;
            }
        }
        if (rows.Count>500000) throw Error("Blocked");
        if (search.ObjectsOnly && search.Ids==null && rows.Count>1)
        {
            var (version,document)=documents.Relations(view.Stamp);
            if (version>0)
            {
                var matching=rows.Select(a=>new AssetReference(view.Stamp.LibraryId,a.AssetId,a.Rev)).ToHashSet();
                var groups=SceneTrove.Modules.Relations.Application.RelationEngine.Confirmed(view.Stamp,version,document,matching);
                var hidden=groups.SelectMany(g=>g.Members.Where(m=>m!=g.Preferred)).Select(m=>m.AssetId).ToHashSet();
                var heads=groups.Select(g=>g.Preferred.AssetId).ToHashSet();
                rows.RemoveAll(a=>hidden.Contains(a.AssetId));
                for(int i=0;i<rows.Count;i++)
                    if (heads.Contains(rows[i].AssetId)) rows[i]=rows[i] with {Reason=[..rows[i].Reason,"representations"]};
            }
        }
        var frozen=new Frozen(view.Stamp,Guid.NewGuid().ToString("N"),rows.OrderBy(r=>r.Name,StringComparer.OrdinalIgnoreCase)
            .ThenBy(r=>r.SourceId,StringComparer.Ordinal).ThenBy(r=>r.ObjectKey,StringComparer.Ordinal).ToArray(),
            unknown,tall,Environment.TickCount64,CatalogAttributes.Options(rows));
        scope.Verify(view.Stamp,ct);
        lock(gate)
        {
            while(lists.Count>=32 || lists.Count>0 && lists.Values.Sum(p=>(long)p.Rows.Length)+rows.Count>500000)
                lists.Remove(lists.MinBy(p=>p.Value.Created).Key);
            lists.Add(frozen.Id,frozen);
        }
        return Slice(frozen,0);
    },ct);

    Frozen Resolve(string id,CancellationToken ct)
    {
        Frozen? page;
        lock(gate) page=lists.GetValueOrDefault(id);
        if (page==null || Environment.TickCount64-page.Created>=300000) throw Error("ListExpired");
        var current=scope.Browsable(ct).Stamp;
        if (current==page.Stamp) return page;
        if (!store.CanContinue(page.Stamp,current)) throw Error("ListExpired");
        return page with {RefreshAvailable=true};
    }

    static Page Slice(Frozen page,int offset)
    {
        if (offset<0 || offset>page.Rows.Length || offset%60!=0) throw Error("InvalidInput");
        var items=page.Rows.Skip(offset).Take(60).ToArray();
        int end=offset+items.Length;
        return new(page.Stamp.InstanceId,page.Id,page.Stamp.ScopeEpoch,page.Stamp.CatalogRev,offset,
            page.Rows.Length,page.Unknown,items,end<page.Rows.Length?end.ToString():null,TooTall:page.TooTall,RefreshAvailable:page.RefreshAvailable,Attributes:page.Choices);
    }

    public Task<Page> PageAsync(string list,int start,CancellationToken ct)
    {
        var result=Slice(Resolve(list,ct),start);
        if(result.Items.Any(x=>x.Attributes?.MainColor!=null))
        {
            var view=scope.Browsable(ct);
            var evidence=Attributes(view,null,ct);
            var items=view.Assets.ToDictionary(a=>a.Id);
            var checkedFiles=new Dictionary<string,bool>();
            foreach(var row in result.Items.Where(x=>x.Attributes?.MainColor!=null))
                if(!items.TryGetValue(row.AssetId,out var asset) || row.Attributes!=evidence.Get(asset,checkedFiles))
                    throw Error("ListExpired");
            scope.Verify(view.Stamp,ct);
        }
        return Task.FromResult(result);
    }
    public Task<ItemPosition> LocateAsync(string listId,string assetId,CancellationToken ct)
    {
        int index=Array.FindIndex(Resolve(listId,ct).Rows,a=>a.AssetId==assetId);
        return Task.FromResult(new ItemPosition(listId,index<0?null:index));
    }

    public Task<DirectoryPage> FoldersAsync(string? sourceId,string? folder,bool objectsOnly,CancellationToken ct) =>
        Task.FromResult(Folders(null,sourceId,folder,objectsOnly,ct));

    internal DirectoryPage Folders(PackScope? pack,string? sourceId,string? folder,bool objectsOnly,CancellationToken ct)
    {
        var view=scope.Browsable(ct);
        if (pack!=null && !view.Packs.Any(p=>p.Id==pack.PackId && p.Generation.ToString()==pack.Generation))
            throw Error("ScopeChanged");
        var chosen=view.Assets.Where(a=>(pack==null || a.PackId==pack.PackId) && (!objectsOnly || a.Entry));
        var nodes=new List<DirectoryNode>();
        if (sourceId==null)
        {
            foreach(var root in view.Roots)
            {
                var items=chosen.Where(a=>a.SourceId==root.Id).ToArray();
                if(items.Length>0) nodes.Add(new(root.Id,root.Name,null,items.Length,items.Any(x=>x.File.Key.Contains('/'))));
            }
        }
        else
        {
            string prefix=folder??"";
            var descendants=chosen.Where(a=>a.SourceId==sourceId && a.File.Key.StartsWith(prefix,StringComparison.Ordinal))
                .Select(a=>a.File.Key[prefix.Length..]).Where(s=>s.Contains('/'));
            foreach(var group in descendants.GroupBy(x=>x[..x.IndexOf('/')],StringComparer.Ordinal))
                nodes.Add(new(sourceId,group.Key,prefix+group.Key+"/",group.Count(),group.Any(k=>k.Count(c=>c=='/')>1)));
        }
        return new(view.Stamp.ScopeEpoch,view.Stamp.CatalogRev,nodes.ToArray());
    }
}
