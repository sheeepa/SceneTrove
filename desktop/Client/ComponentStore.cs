using System.Text;
using Shijing.Contracts;

namespace Shijing.Client;

// This installer owns files only under the selected library. It never edits the catalog
// or launches a model. Core independently admits the selected folders on next startup.
public sealed partial class ComponentStore(string home):IComponents
{
    readonly string root=Path.Combine(home,"Components");
    string Marker(PackSpec spec)=>Path.Combine(root,spec.Role+".current");
    string Folder(PackSpec spec,string id)=>Path.Combine(root,spec.Role+"-"+id);
    (string Id,bool Enabled)? Selected(PackSpec spec)
    {
        LocalPaths.ValidateLocal(root);
        string marker=Marker(spec);
        if(!Path.Exists(marker))return null;
        using var file=ComponentPackage.ReadFile(marker);
        if(file.Length is not (35 or 36))throw new InvalidDataException(TextOf("组件登记记录损坏。"));
        var data=new byte[file.Length];
        file.ReadExactly(data);
        var value=Encoding.ASCII.GetString(data).Split(':');
        if(value is not ["on" or "off",var id] || id.Length!=32 ||
           !id.All(c=>char.IsAsciiDigit(c) || c is >= 'a' and <= 'f'))
            throw new InvalidDataException(TextOf("组件登记记录格式错误。"));
        return (id,value[0]=="on");
    }

    PackStatus State(PackSpec spec)
    {
        try
        {
            if(Selected(spec) is not {} slot)return PackStatus.Missing;
            var folder=Folder(spec,slot.Id);
            LocalPaths.ValidateLocal(folder);
            ComponentPackage.CheckHeader(spec,folder);
            return slot.Enabled?PackStatus.Registered:PackStatus.Disabled;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException)
        {return PackStatus.Damaged;}
    }

    bool Available(PackSpec spec)=>spec.Requires.All(role=>State(PackSpec.Get(role))==PackStatus.Registered);
    public LocalPack[] ListPacks()=>PackSpec.Catalog.Select(p=>
        new LocalPack(p.Role,p.Archive,p.Bytes,p.Files,State(p),Available(p))).ToArray();

    public Task UpdatePackAsync(ComponentUpdate action,IProgress<ComponentProgress> progress,CancellationToken token)=>
        Task.Run(()=>Update(action,progress,token),token);

    void Update(ComponentUpdate action,IProgress<ComponentProgress> progress,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var spec=PackSpec.Get(action.Role);
        LocalPaths.ValidateLocal(root);
        if(action.Action!=PackAction.Disable && !Available(spec))
            throw new IOException(TextOf("请先安装并启用智能检索组件。"));
        Directory.CreateDirectory(root);
        LocalPaths.ValidateLocal(root);
        var gate=Path.Combine(root,"components.lock");
        if(new FileInfo(gate).LinkTarget!=null)throw new IOException(TextOf("组件位置不可用。"));
        using var lease=new FileStream(gate,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        if(lease.Length!=0)throw new IOException(TextOf("组件目录被占用。"));
        var initial=Selected(spec);
        var next=initial?.Id;
        switch(action.Action)
        {
            case PackAction.Install:
            case PackAction.Copy:
                next=Guid.NewGuid().ToString("N");
                var incoming=Path.Combine(root,"Incoming-"+next);
                var source=action.Source??throw new InvalidDataException();
                if(action.Action==PackAction.Copy)CopyFrom(source,spec,incoming,progress,token);
                else ComponentPackage.Install(spec,source,incoming,progress,token);
                ComponentPackage.Verify(spec,incoming,progress,token);
                token.ThrowIfCancellationRequested();
                Directory.Move(incoming,Folder(spec,next));
                break;
            case PackAction.Verify:
            case PackAction.Enable:
                if(next==null)throw new IOException(TextOf("尚未安装此组件。"));
                ComponentPackage.Verify(spec,Folder(spec,next),progress,token);
                if(action.Action==PackAction.Verify)return;
                break;
            case PackAction.Disable:
                if(next==null)throw new IOException(TextOf("尚未安装此组件。"));
                break;
            default:throw new InvalidDataException();
        }
        token.ThrowIfCancellationRequested();
        LocalPaths.ValidateLocal(root);
        if(initial!=Selected(spec))throw new IOException(TextOf("组件登记已变化，未切换。"));
        var update=Path.Combine(root,Guid.NewGuid().ToString("N")+".pending");
        using(var stream=new FileStream(update,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            stream.Write(Encoding.ASCII.GetBytes((action.Action==PackAction.Disable?"off:":"on:")+next));
            stream.Flush(true);
        }
        File.Move(update,Marker(spec),initial!=null);
    }
}

public sealed partial class CoreHost:IComponents
{
    public LocalPack[] ListPacks()=>new ComponentStore(directory).ListPacks();
    public Task UpdatePackAsync(ComponentUpdate change,IProgress<ComponentProgress> log,CancellationToken ct)=>
        new ComponentStore(directory).UpdatePackAsync(change,log,ct);
}
