using System.Text;
using SceneTrove.Contracts;

namespace SceneTrove.Client;

// The source is explicitly chosen, read-only and untrusted. Never link to it,
// execute old code or copy database files along with a component.
public sealed partial class ComponentStore
{
    static string Identity(string path)
    {
        using var file=ComponentPackage.ReadFile(path);
        if(file.Length!=32)throw new InvalidDataException();
        var raw=new byte[32];
        file.ReadExactly(raw);
        string id=Encoding.ASCII.GetString(raw);
        if(!Guid.TryParseExact(id,"N",out _))throw new InvalidDataException();
        return id;
    }

    static string PriorSlot(string library,PackSpec spec)
    {
        LocalPaths.ValidateLocal(library);
        if(!Path.GetFileName(library).Equals("LibraryData",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var id=Identity(Path.Combine(library,"NativeLibrary.id"));
        const string stamp="Shijing.Light15";
        if(!new[]{stamp,"Shijing.Platform15Studio","Shijing.Platform15Formats","Shijing.Platform15Packs","Shijing.Platform15","Shijing.Light14","Shijing.Light13","Shijing.PublicBeta1"}.Any(name=>
           File.Exists(Path.Combine(library,name)) && Identity(Path.Combine(library,name))==id))
            throw new InvalidDataException();
        var source=new ComponentStore(library);
        var slot=source.Selected(spec)??throw new InvalidDataException();
        var directory=source.Folder(spec,slot.Id);
        LocalPaths.ValidateLocal(directory);
        ComponentPackage.CheckHeader(spec,directory);
        return directory;
    }

    internal static PackFile InspectPrevious(string role,string library)
    {
        var spec=PackSpec.Get(role);
        _=PriorSlot(library,spec);
        return new(role,library,spec.Bytes,true);
    }

    static void CopyFrom(string library,PackSpec spec,string fresh,IProgress<ComponentProgress> progress,CancellationToken token)
    {
        var previous=PriorSlot(library,spec);
        if(previous.Equals(fresh,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        ComponentPackage.Verify(spec,previous,progress,token);
        if(new DriveInfo(Path.GetPathRoot(fresh)!).AvailableFreeSpace<spec.Bytes+512L*1024*1024 ||
           Path.Exists(fresh))throw new IOException();
        var expected=ComponentPackage.CheckHeader(spec,previous);
        Directory.CreateDirectory(fresh);
        LocalPaths.ValidateLocal(fresh);
        var bytes=new byte[512*1024];
        long done=0;
        foreach(var name in expected.Keys.Append("SHA256SUMS.txt"))
        {
            token.ThrowIfCancellationRequested();
            var path=Path.Combine(previous,name.Replace('/','\\'));
            LocalPaths.ValidateLocal(path);
            using var input=ComponentPackage.ReadFile(path);
            bool manifest=name=="SHA256SUMS.txt";
            if(input.Length>(manifest?8L*1024*1024:spec.Bytes-done))throw new InvalidDataException();
            var destination=Path.Combine(fresh,name.Replace('/','\\'));
            LocalPaths.ValidateLocal(destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            LocalPaths.ValidateLocal(destination);
            using var output=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            for(int n;(n=input.Read(bytes))>0;)
            {
                token.ThrowIfCancellationRequested();
                output.Write(bytes,0,n);
                if(!manifest)done+=n;
            }
            progress.Report(new("install",done,spec.Bytes));
        }
        if(done!=spec.Bytes || PriorSlot(library,spec)!=previous)throw new InvalidDataException();
    }
}
