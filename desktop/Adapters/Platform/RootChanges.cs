using System.Collections.Concurrent;
using SceneTrove.Modules.Library.Contracts;

namespace SceneTrove.Adapters.Platform;

public sealed class RootChanges : IDisposable
{
    readonly Dictionary<string,FileSystemWatcher> watchers=[];
    readonly ConcurrentDictionary<string,long> touched=[];
    readonly Lock gate = new();
    readonly Dictionary<string,(string Source,long Until)> tickets=[];
    bool disposed;
    public void Watch(LinkedRoot source)
    {
        lock(gate)
        {
            if (disposed) return;
            if (watchers.Remove(source.Id,out var previous)) previous.Dispose();
            touched.TryRemove(source.Id,out _);
            if (!source.Linked || !source.Online || !source.Watch) return;
            var watcher=new FileSystemWatcher(source.Path)
            {
                IncludeSubdirectories=true,InternalBufferSize=32*1024,NotifyFilter=NotifyFilters.FileName|
                    NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size|NotifyFilters.CreationTime
            };
            void Changed(object sender,FileSystemEventArgs e) => Dirty(source.Id);
            watcher.Created+=Changed;
            watcher.Changed+=Changed;
            watcher.Renamed+=Changed;
            watcher.Deleted+=Changed;
            watcher.Error+=(_,_)=>Dirty(source.Id);
            try { watcher.EnableRaisingEvents=true; watchers.Add(source.Id,watcher); }
            catch { watcher.Dispose(); throw; }
        }
    }

    public void Dirty(string source) => touched[source]=Environment.TickCount64;
    public (string? Source,string? Ticket) Next(LinkedRoot[] roots)
    {
        lock(gate)
        {
            long now=Environment.TickCount64;
            foreach(var key in tickets.Where(x=>x.Value.Until<=now).Select(x=>x.Key).ToArray())
            {
                Dirty(tickets[key].Source);
                tickets.Remove(key);
            }
            foreach(var root in roots)
            {
                if (!root.Linked || !root.Online || !root.Watch || root.Phase!="complete") continue;
                if (!touched.TryGetValue(root.Id,out long last) || now-last<1200 ||
                    !touched.TryRemove(new KeyValuePair<string,long>(root.Id,last))) continue;
                string ticket=Guid.NewGuid().ToString("N");
                tickets.Add(ticket,(root.Id,now+10000));
                return (root.Id,ticket);
            }
            return (null,null);
        }
    }

    public bool Take(string id,string ticket)
    {
        lock(gate) return tickets.Remove(ticket,out var row) && row.Source==id && row.Until>Environment.TickCount64;
    }

    public void Dispose()
    {
        lock(gate)
        {
            disposed=true;
            foreach(var watcher in watchers.Values) watcher.Dispose();
            watchers.Clear();
            touched.Clear();
            tickets.Clear();
        }
    }
}
