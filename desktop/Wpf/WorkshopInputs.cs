using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using Shijing.Presentation;
using Shijing.Contracts;

namespace Shijing.Wpf;
public partial class WorkshopWindow
{
    void CountInputs()
    {
        TotalItems.Text=TextOf("本次输入")+"    "+changes.Count(c=>!c.Skip)+" / "+changes.Count;
        SourceSummary.Text=scene!=null?TextOf("已保存方案的确定项")+"  ·  "+scene.Title+"  v"+scene.Revision:
            TextOf("从选中项、详情或选材篮开始。取消勾选可从本批排除。");
    }
    async Task Cards()
    {
        Members.Children.Clear();CountInputs();
        for(int i=0;i<inputs.Count;i++)
        {
            int index=i;
            var item=inputs[i];
            var box=Section(Members);
            var head=new DockPanel();
            var badge=new Image{Source=await cache.GetAsync(item,96,closing.Token),Width=54,Height=54,Stretch=Stretch.Uniform,
                Margin=new Thickness(3,0,9,5)};
            DockPanel.SetDock(badge,Dock.Left);head.Children.Add(badge);
            var titles=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var include=new CheckBox{Content=(index+1)+". "+new Tile(item).ShortTitle,ToolTip=item.ObjectKey,
                IsChecked=!changes[index].Skip,Margin=new Thickness(0,2,0,0),FontWeight=FontWeights.SemiBold};
            include.Click+=(_,_)=>{changes[index]=changes[index] with{Skip=include.IsChecked!=true};InvalidatePreview();CountInputs();};
            titles.Children.Add(include);
            var type=Label(new Tile(item).Type+"   ·   "+model.LabelFor(item.SourceId),12,"Subtle");
            type.TextWrapping=TextWrapping.NoWrap;type.TextTrimming=TextTrimming.CharacterEllipsis;
            titles.Children.Add(type);head.Children.Add(titles);box.Children.Add(head);
            var edit=new Expander{Header=TextOf("命名与用途"),Foreground=Paint("Subtle"),Margin=new Thickness(2,3,2,0)};
            var zone=new StackPanel();
            zone.Children.Add(Label(TextOf("自定词干（空白跟随规范）"),12,"Subtle"));
            var name=Input("Stem"+i,changes[index].Stem);
            name.TextChanged+=(_,_)=>{changes[index]=changes[index] with{Stem=name.Text};InvalidatePreview();};
            AutomationProperties.SetName(name,TextOf("自定词干"));
            zone.Children.Add(name);
            if(item.Kind is "mapImage" or "image" or "texture")
            {
                var roles=WorkshopText.Roles;
                var selector=Menu("Role"+i,[TextOf("自动判断用途"),..roles.Select(WorkshopText.Role)],
                    Array.IndexOf(roles,changes[index].Usage)+1,TextOf("贴图用途"));
                selector.SelectionChanged+=(_,_)=>{
                    changes[index]=changes[index] with{Usage=selector.SelectedIndex<=0?"":roles[selector.SelectedIndex-1]};
                    InvalidatePreview();
                };
                zone.Children.Add(selector);
            }
            edit.Content=zone;box.Children.Add(edit);
        }
    }
    async void AppendClick(object sender,RoutedEventArgs e)=>await Run(async()=>{
        if(scene!=null)return;
        InvalidatePreview();
        StartPage(null,TextOf("添加输入"),TextOf("可选当前图库中的文件、选材篮和已知配套贴图。最多 32 件。"));
        var known=inputs.Select(a=>a.AssetId).ToHashSet();
        var candidates=new List<Asset>();
        foreach(var root in inputs.Where(i=>i.Kind is "model" or "staticMesh" or "material").Take(8))
        {
            var graph=await model.RelationsAsync(root);
            foreach(var v in graph.Items)
                if(v.Kind=="input" && v.Item is {} file && known.Add(file.AssetId))candidates.Add(file);
        }
        foreach(var key in (model.Desk?.Basket??[]).Take(32))
            if(known.Add(key) && await model.ResolveAsync(key) is {} tile)candidates.Add(tile.Asset);
        foreach(var tile in model.LoadedTiles.Take(80))
            if(known.Add(tile.Asset.AssetId))candidates.Add(tile.Asset);
        var choices=new List<(CheckBox,Asset)>();
        async Task Add()
        {
            if(choices.Count(v=>v.Item1.IsChecked==true)+inputs.Count>32)
            {Message.Text=TextOf("请先选取不超过 32 件物件。");return;}
            foreach(var (toggle,item) in choices)if(toggle.IsChecked==true)AddItem(item);
            await Cards();
            if(inputs.Count>0)await Audit();
        }
        DetailArea.Children.Add(ButtonFor("UseInputs",TextOf("加入本次处理"),Add,true));
        foreach(var a in candidates.Take(128))
        {
            var picker=new CheckBox{Content=new Tile(a).Type+"   ·   "+a.ObjectKey,ToolTip=a.ObjectKey,Margin=new Thickness(6,8,2,8)};
            DetailArea.Children.Add(picker);choices.Add((picker,a));
        }
        if(choices.Count==0)Message.Text=TextOf("没有更多可用文件。可回图库多选后再打开。");
    });

    void EditPolicy(object sender,RoutedEventArgs args)
    {
        if(template==null)return;
        InvalidatePreview();
        var selected=template;
        var rule=selected.Policy;
        StartPage(null,TextOf("项目规范"),TextOf("内置规范只读。保存副本后可追加新版。规范不保存素材路径或工程权限。"));
        var form=Section(DetailArea);
        var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
        form.Children.Add(grid);
        TextBox Field(string label,string value,int length=64)
        {
            var line=new StackPanel{Margin=new Thickness(0,0,10,0)};
            line.Children.Add(Label(label,12,"Subtle"));
            var input=Input("",value,length);
            AutomationProperties.SetName(input,label);
            line.Children.Add(input);grid.Children.Add(line);return input;
        }
        var caption=Field(TextOf("规范名称"),rule.Label);
        caption.Name="WorkflowLabel";
        var engine=Field(TextOf("目标 UE 版本"),rule.Engine,12);
        var variant=Field(TextOf("命名变体"),rule.Variant);
        var master=Field(TextOf("主材质路径（建议）"),rule.Master,200);
        var height=Field(TextOf("高度上限（毫米）"),rule.MaxMm.ToString());
        var triangles=Field(TextOf("三角形上限"),rule.MaxTriangles.ToString());
        var slots=Field(TextOf("材质槽上限"),rule.MaxSlots.ToString());
        var edge=Field(TextOf("贴图长边上限"),rule.MaxEdge.ToString());
        var note=Field(TextOf("例外说明"),rule.Exception,240);
        var allowed=Field(TextOf("允许格式（空格分隔）"),string.Join(" ",rule.Allowed),150);
        var setup=new WrapPanel();
        var typed=new CheckBox{Content=TextOf("添加类型前缀"),IsChecked=rule.Naming=="typed",Margin=new Thickness(5)};
        var number=new CheckBox{Content=TextOf("顺序编号"),IsChecked=rule.Number,Margin=new Thickness(5)};
        setup.Children.Add(typed);setup.Children.Add(number);form.Children.Add(setup);
        var layouts=new[]{"ORM","RMA","MRA"};
        var normals=new[]{"keep","GL","DX"};
        var styles=new WrapPanel();
        var layout=Menu("ChannelLayout",layouts,Array.IndexOf(layouts,rule.Layout),TextOf("通道排列"));
        var direction=Menu("TargetNormal",[TextOf("方向由用户指定"),"OpenGL","DirectX"],Array.IndexOf(normals,rule.Normal),TextOf("目标法线"));
        styles.Children.Add(Label(TextOf("通道排列")));styles.Children.Add(layout);
        styles.Children.Add(Label(TextOf("目标法线")));styles.Children.Add(direction);form.Children.Add(styles);
        var settings=new Expander{Header=TextOf("主材质参数映射"),Foreground=Paint("Ink"),Margin=new Thickness(4,8,4,4)};
        grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
        settings.Content=grid;form.Children.Add(settings);
        var fields=WorkshopText.Roles.Select((s,i)=>Field(WorkshopText.Role(s),rule.Params[i])).ToArray();
        form.Children.Add(Label(TextOf("目标为 UE 的厘米与 Z 向上约定。副本保留源文件坐标，不缩放几何。"),12,"Subtle"));
        async Task Store(bool create)
        {
            static uint Numeric(TextBox t)=>uint.TryParse(t.Text,out var v)?v:0;
            var policy=rule with {Label=caption.Text.Trim(),Engine=engine.Text.Trim(),Variant=variant.Text,Master=master.Text.Trim(),
                MaxMm=Numeric(height),MaxTriangles=Numeric(triangles),MaxSlots=Numeric(slots),MaxEdge=Numeric(edge),
                Exception=note.Text,Allowed=allowed.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries),
                Normal=normals[direction.SelectedIndex],Layout=layouts[layout.SelectedIndex],Number=number.IsChecked==true,
                Naming=typed.IsChecked==true?"typed":"keep",Params=fields.Select(f=>f.Text.Trim()).ToArray()};
            var next=await model.SaveWorkflowAsync(new(create?Guid.NewGuid().ToString("N"):selected.Id,create?"0":selected.Revision,policy));
            await Reload(next.Id);
            if(inputs.Count>0)await Audit();else await ShowHistory();
            Message.Text=TextOf("已保存规范")+"   ·   "+policy.Label+"   v"+next.Revision;
        }
        var actions=new WrapPanel();
        actions.Children.Add(ButtonFor("SaveNewWorkflow",TextOf("另存为新规范"),()=>Store(true),true));
        if(selected.Id!="builtin")actions.Children.Add(ButtonFor("UpdateWorkflow",TextOf("保存新版"),()=>Store(false)));
        DetailArea.Children.Add(actions);
    }
}
