using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using Microsoft.Win32.SafeHandles;

namespace SceneTrove.StudioHost;

internal sealed class LibraryOwner : IDisposable
{
    readonly List<SafeFileHandle> pins=[];
    readonly FileStream marker;
    public LibraryDatabase Database { get; }
    public string Home { get; }
    public string Id { get; }

    public LibraryOwner(LibraryChoice choice)
    {
        Home=Path.GetFullPath(choice.Folder);
        bool create=choice.ExistingId==null;
        if (Path.GetFileName(Home)!="LibraryData") throw new ReadFailure("invalid_library");
        string parent=FileIdentity.Plain(Path.GetDirectoryName(Home)!);
        try
        {
            var homes=new ManagedHomes(parent,parent);
            var verified=create?homes.Suggest(parent):homes.Reconnect(Home);
            if (verified.Folder!=Home || verified.ExistingId!=choice.ExistingId) throw new ReadFailure("invalid_library");
            pins.Add(FileIdentity.DirectoryHandle(parent));
            if (create) FileIdentity.Create(Home);
            pins.Add(FileIdentity.DirectoryHandle(FileIdentity.Plain(Home)));
            var label=Path.Combine(Home,ManagedHomes.Marker);
            Id=choice.ExistingId??Guid.NewGuid().ToString("N");
            if (create)
            {
                using var file=File.Open(label,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                file.Write(System.Text.Encoding.ASCII.GetBytes(Id));
                file.Flush(true);
            }
            marker=File.Open(label,FileMode.Open,FileAccess.Read,FileShare.Read);
            if (FileIdentity.Inspect(marker.SafeFileHandle,label,false).Length!=32) throw new ReadFailure("invalid_library");
            Span<byte> bytes=stackalloc byte[32];
            marker.ReadExactly(bytes);
            if (System.Text.Encoding.ASCII.GetString(bytes)!=Id) throw new ReadFailure("invalid_library");
            var folder=Path.Combine(Home,"Catalog");
            if (create) FileIdentity.Create(folder);
            pins.Add(FileIdentity.DirectoryHandle(FileIdentity.Plain(folder)));
            foreach(var item in Directory.EnumerateFiles(folder))
            {
                using var guard=File.OpenHandle(item,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                FileIdentity.Inspect(guard,item,false);
            }
            Database = new(folder,Id,create);
        }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        try { Database?.Dispose(); }
        finally
        {
            marker?.Dispose();
            foreach(var pin in pins) pin.Dispose();
        }
    }
}
