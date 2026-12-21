using Shijing.Contracts;
namespace Shijing.Presentation;

public sealed partial class Workspace
{
    public bool CanUseExtensions=>Local && client is IExtensions;
    IExtensions Tools=>CanUseExtensions?(IExtensions)client:throw RegisterChanged();
    public static string Measurement(string field)=>field switch{
        "widthMm"=>"X (mm)","depthMm"=>"Y (mm)","heightMm"=>"Z (mm)",
        "widthPx"=>TextOf("像素宽度"),"heightPx"=>TextOf("像素高度"),"triangles"=>TextOf("三角形"),
        "slots"=>TextOf("材质槽"),_=>TextOf("未知")
    };
    public static string ReadingStatus(string note)=>note switch
    {
        "high"=>TextOf("高于上限"),"low"=>TextOf("低于下限"),"ok"=>TextOf("符合"),
        "skip"=>TextOf("不适用"),_=>TextOf("缺少读数")
    };
    public async Task<CheckEntry[]> ValidatorsAsync()
    {
        var generation=sessionEpoch;
        var list=await Tools.ValidatorsAsync(lifetime.Token);
        if(generation!=sessionEpoch || !Local || list.Items.Length>32)throw RegisterChanged();
        return list.Items;
    }
    public async Task<CheckPackage> PreviewExtensionAsync(string file)
    {
        var generation=sessionEpoch;
        var source=Tools.ReadDeclaration(file);
        var result=await Tools.PreviewExtensionAsync(source,lifetime.Token);
        if(generation!=sessionEpoch || !Local || !result.Info.Capabilities.SequenceEqual(["validate"]) ||
           result.Info.Rules.Length is 0 or >7 || result.Info.Digest.Length!=64)throw RegisterChanged();
        return result.Info;
    }
    public async Task SetExtensionAsync(string id,string expected,string action,string? file=null,string? digest=null)
    {
        var generation=sessionEpoch;
        string? document=null;
        if(action=="install" && file!=null)
        {
            document=Tools.ReadDeclaration(file);
            var preview=await Tools.PreviewExtensionAsync(document,lifetime.Token);
            if(preview.Info.Id!=id || preview.Info.Digest!=digest || generation!=sessionEpoch)throw RegisterChanged();
        }
        await Tools.SetExtensionAsync(id,expected,action,document,Guid.NewGuid().ToString("N"),lifetime.Token);
        if(generation!=sessionEpoch || !Local)throw RegisterChanged();
    }
    public Task StopValidationAsync(string op)=>Tools.StopValidationAsync(op,lifetime.Token);
    public async Task<CheckedAsset> ValidateAsync(CheckEntry entry,Asset item,string op)
    {
        var generation=sessionEpoch;
        var scope=Page?.ScopeEpoch;
        var version=Page?.CatalogRev;
        bool Valid()=>generation==sessionEpoch && !PendingRefresh && entry.Enabled && entry.Info!=null &&
            Detail?.Item.AssetId==item.AssetId && Detail.Item.Rev==item.Rev && scope==Page?.ScopeEpoch && version==Page?.CatalogRev;
        if(!Valid())throw RegisterChanged();
        var check=await Tools.ValidateAsync(entry,item,op,lifetime.Token);
        if(!Valid() || check.Id!=entry.Id || check.Generation!=entry.Generation || check.Operation!=op ||
           check.AssetId!=item.AssetId || check.Revision!=item.Rev || check.Notes.Length!=entry.Info!.Rules.Length ||
           check.Notes.Zip(entry.Info.Rules).Any(p=>p.First.Field!=p.Second.Field ||
            p.First.Low!=p.Second.Low || p.First.High!=p.Second.High))throw RegisterChanged();
        return check;
    }
}
