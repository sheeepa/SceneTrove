using Shijing.Contracts;
using System.Text;
namespace Shijing.Client;

public sealed partial class CoreHost : IExtensions
{
    public string ReadDeclaration(string file)
    {
        LocalPaths.ValidateLocal(file);
        if(!Path.GetExtension(file).Equals(".sjcheck",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        using var stream=ComponentPackage.ReadFile(file);
        if(stream.Length is <=0 or >32768)throw new InvalidDataException();
        var bytes=new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1)throw new InvalidDataException();
        return new UTF8Encoding(false,true).GetString(bytes);
    }
    public Task<ExtensionSet> ValidatorsAsync(CancellationToken ct)=>Client.ValidatorsAsync(ct);
    public Task<CheckPreview> PreviewExtensionAsync(string document,CancellationToken ct)=>Client.PreviewExtensionAsync(document,ct);
    public Task<Registered> SetExtensionAsync(string id,string expected,string action,string? document,string op,CancellationToken ct)=>
        Client.SetExtensionAsync(id,expected,action,document,op,ct);
    public Task<CheckedAsset> ValidateAsync(CheckEntry entry,Asset item,string op,CancellationToken ct)=>
        Client.ValidateAsync(entry,item,op,ct);
    public Task StopValidationAsync(string operation,CancellationToken ct)=>Client.StopValidationAsync(operation,ct);
}
public sealed partial class CoreClient
{
    public Task<ExtensionSet> ValidatorsAsync(CancellationToken ct)=>Send<ExtensionSet>("extensions",ct);
    public Task<CheckPreview> PreviewExtensionAsync(string document,CancellationToken ct)=>
        Send<CheckPreview>("extensions/preview",ct,_=>new{document});
    public Task<Registered> SetExtensionAsync(string id,string expected,string action,string? document,string op,CancellationToken ct)=>
        Send<Registered>("extensions/configure",ct,_=>new{id,expected,action,document},op);
    public Task<CheckedAsset> ValidateAsync(CheckEntry entry,Asset item,string op,CancellationToken ct)=>
        Send<CheckedAsset>("extensions/validate",ct,_=>new{entry.Id,entry.Generation,item.AssetId,revision=item.Rev},op);
    public Task StopValidationAsync(string operation,CancellationToken ct)=>
        Send<Cancellation>("extensions/cancel",ct,_=>new{operation});
}
