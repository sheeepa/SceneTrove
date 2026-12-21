using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;
public partial class WorkshopWindow
{
    ChannelPack? masks;
    NormalChange? normal;
    Func<bool>? applyTexture;
    async void TextureClick(object sender,RoutedEventArgs e)=>await Run(Channels);
    async Task Channels()
    {
        InvalidatePreview();
        StartPage(TextureTab,TextOf("贴图处理"),TextOf("主通道以数据值读取。仅生成新文件，底色图和原始贴图保持原样。"));
        if(inputs.Count==0){Message.Text=TextOf("请先添加输入。");return;}
        var data=await model.ReviewInputsAsync(Scope());
        var images=data.Items.Select((row,i)=>(row,i)).Where(v=>v.row.Width!=null && !v.row.Skip).ToArray();
        if(images.Length==0)
        {
            Message.Text=TextOf("请添加独立图片或模型依赖的贴图。");
            return;
        }
        var rule=template!.Policy;
        var sample=images.Select(v=>"#"+(v.i+1)+"  "+new Tile(v.row.Asset).ShortTitle+"   ·   "+v.row.Width+"×"+v.row.Height).ToArray();
        var pack=Section(DetailArea);
        CheckBox Toggle(Panel target,string name,string label,bool value)
        {
            var check=new CheckBox{Name=name,Content=new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap},IsChecked=value,Margin=new Thickness(4,7,5,7)};
            target.Children.Add(check);return check;
        }
        var enable=Toggle(pack,"PackMasks",TextOf("合并数据通道")+"   ·   "+rule.Layout,masks!=null);
        enable.Foreground=Paint("Accent");enable.FontWeight=FontWeights.SemiBold;
        var label=Input("MaskStem",masks?.Stem??"Surface",60);
        AutomationProperties.SetName(label,TextOf("纹理词干"));
        pack.Children.Add(Label(TextOf("纹理词干"),12,"Subtle"));pack.Children.Add(label);
        string[] components=["R","G","B","A"];
        string[] uses=["occlusion","roughness","metallic","opacity"];
        string[] defaults=[TextOf("请选择"),TextOf("常量 0"),TextOf("常量 1"),TextOf("不输出 Alpha")];
        var selectors=new List<(ComboBox Item,ComboBox Channel)>();
        for(int i=0;i<4;i++)
        {
            var grid=new Grid{Margin=new Thickness(0,1,0,0)};
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(158)});
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(76)});
            var slot=i==3?"A":"RGB"[rule.Layout.IndexOf("ORM"[i])].ToString();
            grid.Children.Add(Label(slot+"    "+WorkshopText.Role(uses[i]),13));
            int fixedCount=i==3?4:3;
            var prior=masks?.Channels[i];
            var likely=images.Where(v=>v.row.Usage==uses[i]).ToArray();
            int pick=0;
            int channel=0;
            if(prior!=null)
            {
                pick=prior.Pick is {} key?Array.FindIndex(images,v=>v.i==key)+fixedCount:
                    prior.Channel switch{"0"=>1,"1"=>2,"drop"=>3,_=>0};
                if(prior.Pick.HasValue && pick<fixedCount)pick=0;
                channel=Math.Max(0,Array.IndexOf(components,prior.Channel));
            }
            else if(i<3)
            {
                if(likely.Length==1)pick=Array.FindIndex(images,v=>v.i==likely[0].i)+fixedCount;
                else if(likely.Length==0)
                {
                    var orm=images.Where(v=>v.row.Usage=="orm").ToArray();
                    if(orm.Length==1){pick=Array.FindIndex(images,v=>v.i==orm[0].i)+fixedCount;channel=i;}
                }
            }
            var asset=Menu("Map"+i,[..defaults.Take(fixedCount),..sample],pick,WorkshopText.Role(uses[i]));
            var lane=Menu("Component"+i,components,channel,TextOf("来源通道"));
            selectors.Add((asset,lane));
            lane.IsEnabled=pick>=fixedCount;
            asset.SelectionChanged+=(_,_)=>lane.IsEnabled=asset.SelectedIndex>=fixedCount;
            Grid.SetColumn(asset,1);Grid.SetColumn(lane,2);
            grid.Children.Add(asset);grid.Children.Add(lane);pack.Children.Add(grid);
        }
        var inverse=Toggle(pack,"InvertSmooth",TextOf("输入为光滑度，并确认粗糙度等于 1 减光滑度"),masks?.Complementary==true);
        var resize=Toggle(pack,"Resample",TextOf("尺寸不同也允许按第一张实图宽高做最近邻重采样"),masks?.Resize==true);
        var linear=Toggle(pack,"Linear",TextOf("确认读取原始数据值，不做底色伽马变换；已核对 Alpha 处理"),masks?.Linear==true);
        var action=Section(DetailArea);
        var flip=Toggle(action,"ConvertNormal",TextOf("另存法线方向转换副本（仅反转绿色通道）"),normal!=null);
        flip.Foreground=Paint("Accent");
        var select=Menu("NormalSource",[TextOf("请选择"),..sample],normal==null?0:Array.FindIndex(images,v=>v.i==normal.Pick)+1,TextOf("法线贴图"));
        var which=Menu("NormalDirection",[TextOf("请选择方向"),"OpenGL → DirectX","DirectX → OpenGL"],normal==null?0:normal.To=="DX"?1:2,TextOf("方向"));
        action.Children.Add(select);action.Children.Add(which);
        applyTexture=()=>{
            bool Fail(){Message.Text=TextOf("请明确选择数据来源、Alpha 和需要的转换方向。");return false;}
            ChannelPack? next=null;NormalChange? change=null;
            if(enable.IsChecked==true)
            {
                if(!linear.IsChecked.GetValueOrDefault() || !label.Text.Any())return Fail();
                var lanes=new List<SourceLane>();
                for(int i=0;i<4;i++)
                {
                    int n=selectors[i].Item.SelectedIndex;
                    if(n<=0)return Fail();
                    var at=n-(i==3?4:3);
                    lanes.Add(at<0?new SourceLane(null,n switch{1=>"0",2=>"1",_=>"drop"}):
                        new SourceLane(images[at].i,components[selectors[i].Channel.SelectedIndex]));
                }
                next=new(label.Text,lanes.ToArray(),inverse.IsChecked==true,resize.IsChecked==true,true);
            }
            if(flip.IsChecked==true)
            {
                if(select.SelectedIndex<=0 || which.SelectedIndex<=0)return Fail();
                change=new(images[select.SelectedIndex-1].i,which.SelectedIndex==1?"GL":"DX",which.SelectedIndex==1?"DX":"GL");
            }
            masks=next;normal=change;
            applyTexture=null;
            return true;
        };
        DetailArea.Children.Add(ButtonFor("CheckChannels",TextOf("预览数据通道与输出"),Plan,true));
        var usage=Section(DetailArea);
        foreach(var (row,i) in images)
            usage.Children.Add(Label("#"+(i+1)+"  "+Measurement(row)+"   ·   "+WorkshopText.Role(row.Usage)+
                (row.Origin=="filename"?"   ·   "+TextOf("名称线索"):""),13,"Subtle"));
        Message.Text=TextOf("未确认的空通道不会自动补值。预览为显示映射，浮点结果保留为 EXR。");
    }
}
