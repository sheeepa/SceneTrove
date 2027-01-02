using System.Security.Cryptography;
using System.Text;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class ProjectDelivery : IEditorNavigation
{
    sealed record Pair(HostRegistration Peer,EditorProject Project,string Root);
    readonly Dictionary<string,string> exchanges=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Pair> editors=new(StringComparer.Ordinal);
    long watchGeneration;
    readonly SemaphoreSlim discovery=new(1,1);
    CatalogStamp? editorStamp;
    string[] candidates=[];
    public bool Listening {get {lock(sync)return !closed && exchanges.Count>0;}}

    // Same canonical Windows path and UTF-8 SHA-256 as SceneTroveExchange::TargetKey.
    internal static string ProjectKey(string file)=>Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(file).Replace('/','\\').ToLowerInvariant())));

    public void Watch(string directory)
    {
        using var folder=new ArchiveFiles.Folder(directory);
        FileTransfer.Protect(folder.Name);
        lock(sync)
        {
            if(closed || exchanges.Count>=8 && !exchanges.ContainsKey(folder.Name))throw Unavailable();
            exchanges[folder.Name]=folder.Identity.Value;
            watchGeneration++;
        }
    }
    public void StopWatching()
    {
        lock(sync){watchGeneration++;exchanges.Clear();editors.Clear();editorStamp=null;candidates=[];}
    }

    static bool Content(string key)=>ArchiveFiles.Key(key) && key.Length<=2048 &&
        (key.EndsWith(".uasset",FileIdentity.Compare) || key.EndsWith(".umap",FileIdentity.Compare)) &&
        (key.StartsWith("Content/",FileIdentity.Compare) ||
            key.StartsWith("Plugins/",FileIdentity.Compare) && key.Contains("/Content/",FileIdentity.Compare));

    string[] Candidates(CancellationToken ct)
    {
        var stamp=scope.Stamp;
        lock(sync)if(editorStamp==stamp)return candidates;
        var view=scope.Browsable(ct);
        var roots=view.Roots.Where(r=>r.Linked && r.Online).ToDictionary(r=>r.Id);
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var root in roots.Values)
        {
            paths.Add(root.Path);
            // A link to Content or a subfolder does not grant a read of its parents.
            for(var p=new DirectoryInfo(root.Path);p?.Parent!=null;p=p.Parent)
                if(p.Name.Equals("Content",FileIdentity.Compare))paths.Add(p.Parent.FullName);
        }
        foreach(var row in view.Assets)
            if(row.File.Key.EndsWith(".uproject",FileIdentity.Compare) && roots.TryGetValue(row.SourceId,out var root))
                paths.Add(Path.GetDirectoryName(Path.Combine(root.Path,row.File.Key))!);
        lock(sync){editorStamp=view.Stamp;return candidates=paths.ToArray();}
    }

    public async Task<EditorProject[]> ConnectedAsync(CancellationToken ct)
    {
        await discovery.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return await Task.Run(()=>
            {
                KeyValuePair<string,string>[] watched;
                long version;
                lock(sync){watched=exchanges.ToArray();version=watchGeneration;}
                if(watched.Length==0)return Array.Empty<EditorProject>();
                var live=new List<HostRegistration>();
                foreach(var (path,identity) in watched)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        using var folder=new ArchiveFiles.Folder(path);
                        if(folder.Identity.Value!=identity)continue;
                        live.AddRange(HostRegistration.Discover(path,ct).Where(p=>
                            p.Endpoint is {Host:"ue",Preset:"ue-static-v2"} && EditorMailbox.Exists(p)));
                    }
                    catch(Exception e) when(e is ReadFailure or IOException or UnauthorizedAccessException){}
                }
                var locations=live.Count==0?[]:Candidates(ct);
                var found=new List<(HostRegistration Host,string Root)>();
                foreach(var group in live.GroupBy(p=>p.Endpoint.Session).Where(g=>g.Count()==1))
                {
                    var peer=group.Single();
                    var root=locations.FirstOrDefault(dir=>ProjectKey(Path.Combine(dir,peer.Endpoint.Name))==peer.Endpoint.Project);
                    if(root!=null)found.Add((peer,root));
                }
                lock(sync)
                {
                    if(closed || version!=watchGeneration)throw Stale();
                    foreach(var id in editors.Where(e=>!found.Contains((e.Value.Peer,e.Value.Root))).Select(e=>e.Key).ToArray())
                        editors.Remove(id);
                    foreach(var (host,root) in found)
                    {
                        if(editors.Values.Any(v=>v.Peer==host))continue;
                        var id=Token();
                        editors.Add(id,new(host,new(id,host.Endpoint.Name,host.Endpoint.Session[..8]),root));
                    }
                    return editors.Values.Select(e=>e.Project).OrderBy(p=>p.Name).ThenBy(p=>p.Hint).ToArray();
                }
            },ct).ConfigureAwait(false);
        }
        finally {discovery.Release();}
    }

    Pair CurrentEditor(string id)
    {
        Pair pair;
        lock(sync)pair=!closed && editors.TryGetValue(id,out var p)?p:throw new ReadFailure("host_disconnected");
        pair.Peer.Check();
        if(!EditorMailbox.Exists(pair.Peer))throw new ReadFailure("host_disconnected");
        return pair;
    }
    public void Check(string session)=>_=CurrentEditor(session);

    sealed record Row(EditorMatch Match,LinkedRoot Root,StoredAsset Asset,string Key);
    IEnumerable<Row> ProjectRows(Pair project,Inventory view,PackKey[]? allowed)
    {
        var roots=view.Roots.Where(r=>r.Linked && r.Online).ToDictionary(r=>r.Id);
        var grant=allowed?.ToHashSet();
        var packs=view.Packs.Where(p=>!p.Paused && !p.Hidden)
            .Select(p=>new PackKey(p.SourceId,p.Id,p.Generation.ToString())).Where(p=>grant==null || grant.Contains(p))
            .ToDictionary(p=>p.PackId);
        string prefix=Path.TrimEndingDirectorySeparator(project.Root)+Path.DirectorySeparatorChar;
        foreach(var row in view.Assets)
        {
            if(!packs.TryGetValue(row.PackId,out var pack) || !roots.TryGetValue(row.SourceId,out var root))continue;
            string path=Path.GetFullPath(Path.Combine(root.Path,row.File.Key));
            if(!path.StartsWith(prefix,FileIdentity.Compare))continue;
            string key=path[prefix.Length..].Replace('\\','/');
            if(Content(key))yield return new(new(row.Reference(view.Stamp.LibraryId),pack,row.Entry),root,row,key);
        }
    }

    public Task<EditorScope> ScopeAsync(string session,PackKey[]? allowed,CancellationToken ct)=>Task.Run(()=>
    {
        var pair=CurrentEditor(session);
        var view=scope.Browsable(ct);
        var items=ProjectRows(pair,view,allowed).Select(r=>r.Match).ToArray();
        if(scope.Stamp!=view.Stamp)throw Stale();
        Check(session);
        return new EditorScope(pair.Project,view.Stamp,items);
    },ct);

    public Task LocateAsync(string session,AssetReference[] items,PackKey[]? allowed,
        Func<CancellationToken,Task> verify,CancellationToken ct)=>Task.Run(async ()=>
    {
        if(items.Length is <1 or >24 || items.Distinct().Count()!=items.Length)throw new ReadFailure("invalid_input");
        var pair=CurrentEditor(session);
        var view=scope.Browsable(ct);
        var wanted=items.ToHashSet();
        var rows=ProjectRows(pair,view,allowed).Where(r=>wanted.Contains(r.Match.Asset)).ToArray();
        if(rows.Length!=items.Length)throw Unavailable();
        void Recheck()
        {
            Check(session);
            if(view.Stamp!=scope.Stamp || rows.Any(row=>!scope.Observed(row.Root,row.Asset.File)))throw Stale();
        }
        await verify(ct);
        await EditorMailbox.SelectAsync(pair.Peer,rows.Select(r=>new NavigationFile(r.Key,
            NavigationFile.Fingerprint(r.Asset.File))).ToArray(),Recheck,ct);
    },ct);

    public Task<EditorFocus?> IncomingAsync(CancellationToken ct)=>Task.Run<EditorFocus?>(()=>
    {
        Pair[] active;
        lock(sync)active=editors.Values.ToArray();
        foreach(var pair in active)
        {
            ct.ThrowIfCancellationRequested();
            var packet=EditorMailbox.Incoming(pair.Peer);
            if(packet==null)continue;
            try
            {
                var file=packet.Items.Single();
                if(!Content(file.Key))throw Unavailable();
                var view=scope.Browsable(ct);
                var row=ProjectRows(pair,view,null).SingleOrDefault(r=>r.Key.Equals(file.Key,FileIdentity.Compare));
                if(row==null || file.Stamp!=NavigationFile.Fingerprint(row.Asset.File) ||
                   !scope.Observed(row.Root,row.Asset.File) || scope.Stamp!=view.Stamp)throw Stale();
                Check(pair.Project.Id);
                return new EditorFocus(pair.Project.Id,packet.Id,row.Match.Asset,row.Match.Pack,packet.Action=="pack");
            }
            catch(Exception e) when(e is ReadFailure or InvalidOperationException)
            {EditorMailbox.Reply(pair.Peer,packet.Id,false);}
        }
        return null;
    },ct);

    public void Acknowledge(EditorFocus focus,bool accepted)=>
        EditorMailbox.Reply(CurrentEditor(focus.Session).Peer,focus.Request,accepted);
}
