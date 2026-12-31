using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    public static string FormatStatus(string code)=>code switch
    {
        "ready"=>TextOf("解析完成"),
        "implicitScene"=>TextOf("未指定场景，显示首个场景或根节点"),
        "unsupportedEncoding" or "unsupportedChannels" or "unsupportedDepth"=>TextOf("位深、通道或编码暂不支持"),
        "missingMaterial"=>TextOf("缺少材质库，已保留几何"),
        "badMaterial"=>TextOf("材质信息不完整"),
        "embeddedMedia"=>TextOf("本版仅预览外链纹理"),
        "transformStack" or "invalidAxis" or "invalidUnit"=>TextOf("无法确认变换、轴向或单位"),
        "invalidPolygon" or "badIndex"=>TextOf("面或顶点索引无效"),
        "textEncoding"=>TextOf("请检查文本编码，本版读取 UTF-8"),
        "missingTexture"=>TextOf("找不到贴图，请补齐后重扫"),
        "badImage"=>TextOf("部分贴图无法预览"),
        "missingBuffer"=>TextOf("缺少数据文件，请确认相对位置后重扫"),
        "animated"=>TextOf("暂不支持骨骼或动画"),
        "notStaticTriangles"=>TextOf("仅支持静态三角网格"),
        "blockedReference"=>TextOf("引用超出可读范围或路径不受支持"),
        "budget"=>TextOf("文件或场景超出本版读取上限"),
        "requiredExtension" or "unsupportedVersion" or "sparse" or "extraChunk" or "badComponent"=>TextOf("本版暂不支持此编码或扩展"),
        "scopeChanged" or "sourceChanged"=>TextOf("原件有变，请重新扫描"),
        _=>TextOf("无法解析，请核对文件是否完整")
    };
    public bool MaySetUnit=>client is IMeasurements && Local && Package?.Representation?.Parts.Any(p=>p.Role=="rawSize")==true &&
        Package.Revision==Detail?.Item.Rev && Page!=null && !PendingRefresh && !Scanning && !Saving;
    public async Task SetUnitAsync(Asset item,string unit)
    {
        if(!MaySetUnit || Detail?.Item is not {} current || item.AssetId!=current.AssetId || item.SourceId!=current.SourceId ||
            item.Rev!=current.Rev || client is not IMeasurements service || Page==null)return;
        var epoch=sessionEpoch;
        await service.SetUnitAsync(item.AssetId,item.Rev,Page.CatalogRev,unit,lifetime.Token);
        if(epoch!=sessionEpoch || !Online)return;
        await PollAsync();
        if(epoch!=sessionEpoch || !Online)return;
        if(LoadedTiles.Any(t=>t.Asset.AssetId==item.AssetId))await ShowAsync(item.AssetId);
        if(AutomaticEnabled)Intelligence?.Index.Queue(true);
        Notify(TextOf("已记录来源单位，原始文件保持不变。"));
    }
    public static string TextureUse(string role)=>role switch
    {
        "baseColor"=>TextOf("基础色"),"metalRough"=>TextOf("金属与粗糙度"),"normal"=>TextOf("法线"),
        "metallic"=>TextOf("金属度"),"roughness"=>TextOf("粗糙度"),"occlusion"=>TextOf("环境遮蔽"),
        "emissive"=>TextOf("自发光"),"specular"=>TextOf("高光"),"opacity"=>TextOf("不透明度"),
        "height"=>TextOf("高度图"),_=>TextOf("待核对")
    };
    static string FormatDescription(PackageInfo p,Representation r,string axes)
    {
        var lines=new List<string>{(r.Format+" "+r.Version).Trim()+"   ·   "+FormatStatus(p.Status)};
        if(r.Width is {} width && r.Height is {} height)
        {
            string channels=r.Parts.FirstOrDefault(p=>p.Role=="channels")?.Label??"";
            string space=r.Space switch {"sRGB"=>"sRGB","linear"=>TextOf("线性"),"profile"=>TextOf("内嵌色彩配置"),_=>TextOf("色彩空间未知")};
            lines.Add($"{width} × {height} px   ·   {channels}   ·   {r.Depth} bit");
            lines.Add(space+"   ·   "+(r.Alpha==true?TextOf("有透明通道"):TextOf("无透明通道")));
            if(r.Format is "EXR" or "HDR")lines.Add(TextOf("亮度映射仅用于预览，源数据未修改。"));
            foreach(var part in r.Parts.Where(p=>p.Role=="usage"))
                lines.Add(TextOf("引用用途")+"   ·   "+TextureUse(part.Label));
        }
        if(p.Triangles is {} tris)
        {
            lines.Add(p.XyzMm.All(v=>v!=null)?axes+" m   ·   X / Y / Z":TextOf("物理尺寸未知"));
            lines.Add(TextOf("三角形")+"  "+tris.ToString("N0")+"   ·   "+TextOf("材质槽")+"  "+(p.Slots?.ToString()??"—"));
            if(r.Basis.Length>0)lines.Add(r.Basis+"   "+r.Unit);
            if(r.Parts.FirstOrDefault(v=>v.Role=="rawSize") is {} raw)
                lines.Add(TextOf("原始数值")+"   "+raw.Label+"   "+(r.Unit.Length==0?TextOf("单位未知"):TextOf("用户指定")+" "+r.Unit));
            foreach(var part in r.Parts.Where(v=>v.Role is "object" or "group").Take(3))
                lines.Add(TextOf("组与对象")+"  ·  "+part.Label);
            foreach(var part in r.Parts.Where(v=>v.Role=="material").Take(5))lines.Add(TextOf("材质")+"  ·  "+part.Label);
        }
        if(r.References.Length>0)
        {
            lines.Add(TextOf("外部依赖")+"   "+r.References.Count(v=>v.Available)+" / "+r.References.Length);
            foreach(var item in r.References.OrderBy(v=>v.Available).Take(6))
                lines.Add((item.Available?"":TextOf("缺失")+"  ")+item.Key);
        }
        lines.Add(TextOf("需先转换为 UE 资产"));
        return string.Join("\n",lines);
    }
}
