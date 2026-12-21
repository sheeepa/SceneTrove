using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    async void OpenHealth(object sender,RoutedEventArgs e)=>await RunAsync(HealthWindowAsync);
    static string Reason(string id)=>id switch
    {
        "missing"=>TextOf("已移出"),"badHeader"=>TextOf("包头损坏"),"blockedFile"=>TextOf("文件不可读"),"excludedFolder"=>TextOf("缓存或构建目录"),
        "levelOwned"=>TextOf("关卡对象"),"objectMismatch"=>TextOf("未核对对象名"),"unsupportedHeader"=>TextOf("不支持的包头"),
        "incompleteRegistry"=>TextOf("注册表不完整"),"incompleteTables"=>TextOf("对象表不完整"),"noValidPixels"=>TextOf("无有效像素"),
        "noMatchingPreview"=>TextOf("无同名预览"),"noTable"=>TextOf("无缩略图表"),"sourceChanged"=>TextOf("原件变化"),
        "redirectOrOffline"=>TextOf("链接或离线项"),"classConflict"=>TextOf("类型冲突"),"unsafeFolder"=>TextOf("目录不可读或边界异常"),
        "blockedByFolder"=>TextOf("上层目录未能读取，暂时隐藏"),
        "unreadableFolder"=>TextOf("目录不可读"),_=>id
    };
    public async Task HealthWindowAsync()
    {
        var check=await Model.HealthAsync();
        if(!IsLoaded || !Model.Local)return;
        var content=new StackPanel();
        var title=Text(TextOf("资料库健康"),22);
        title.FontWeight=FontWeights.SemiBold;
        content.Children.Add(title);
        content.Children.Add(Text(Phrase($"在线 {check.Length} / {Model.Sources.Length} 个来源     ·     发现 {check.Sum(h=>h.Discovered):N0} 份     ·     可选 {check.Sum(h=>h.Selectable):N0} 件"),16));
        content.Children.Add(Text(TextOf("按已登记的目录核对。未解析引用仅指本来源内找不到唯一的 /Game 目标。实际导入尚未验证。"),13));
        var pending=check.Where(h=>h.Pending>0 && Model.Sources.Any(s=>s.SourceId==h.SourceId && s.Phase=="complete"))
            .Select(h=>h.SourceId).ToArray();
        if(pending.Length>0)
        {
            content.Children.Add(Text(TextOf("已登记的包还有信息待核对。可以只补齐缺少的类型与预览，不重新枚举目录。")));
            var fill=ActionButton(TextOf("补齐包信息"),async (_,_)=>{
                Panel?.Close();HidePacks();
                await RunAsync(()=>Model.CompleteDetailsAsync(pending));
            });
            fill.IsEnabled=!Model.Scanning;
            content.Children.Add(fill);
        }
        foreach(var s in Model.Sources)
        {
            var group=new StackPanel();
            var label=Text(Model.LabelFor(s.SourceId),16);
            label.Foreground=(Brush)FindResource("Accent");
            group.Children.Add(label);
            var h=check.FirstOrDefault(h=>h.SourceId==s.SourceId);
            if(h==null)group.Children.Add(Text(SourceStatus(s)+TextOf("   ·   可在管理来源中重新连接。")));
            else
            {
                group.Children.Add(Text(Phrase($"发现 {h.Discovered}    可检索文件 {h.Visible}    类与注册一致 {h.Matched}    包内图 {h.Previews}    可选 {h.Selectable}")));
                group.Children.Add(Text(Phrase($"待处理 {h.Pending}    未识别 {h.Unknown}    关卡对象 {h.LevelOwned}    移出 {h.Absent}    跳过 {h.Skipped}    更正过期 {h.Stale}"),13));
                group.Children.Add(Text(Phrase($"路径冲突 {h.Conflict}    挂载待核 {h.UncertainMount}    含未解析引用 {h.Unresolved}"),13));
                if(h.Reasons.Count>0)group.Children.Add(Text(string.Join("  ·  ",h.Reasons.Select(r=>$"{Reason(r.Key)} {r.Value}")),12));
                var matrix=new StackPanel();
                foreach(var row in h.Groups)
                    matrix.Children.Add(Text(Phrase($"{(row.Engine==""?TextOf("版本未知"):row.Kind is "model" or "image" or "mapImage" || row.Engine is "glTF" or "GLB" or "OBJ" or "FBX" or "JPEG" or "TGA" or "PNG" or "EXR" or "HDR"?row.Engine:"UE "+row.Engine)}   /   {Tile.TypeName(row.Kind)}    ·    {row.Files} 份    ·    有图 {row.Previews}    ·    可选 {row.Selectable}"),13));
                group.Children.Add(new Expander{Header=TextOf("按版本与类型展开"),Foreground=Foreground,Content=matrix,Margin=new Thickness(4,6,4,4)});
            }
            content.Children.Add(new Border{Child=group,Background=(Brush)FindResource("Panel"),CornerRadius=new CornerRadius(8),
                Margin=new Thickness(0,6,0,6),Padding=new Thickness(13,9,13,9)});
        }
        Sheet(TextOf("拾景 · 资料库健康"),770,720,content);
    }
}
