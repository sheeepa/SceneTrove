using System.Text;
using System.Windows;
using System.Windows.Controls;
using Shijing.Presentation;
using Shijing.Contracts;

namespace Shijing.Wpf;
public partial class WorkshopWindow
{
    async void AuditClick(object sender,RoutedEventArgs e)=>await Run(Audit);
    static string Measurement(ProjectItem item)
    {
        if(item.Width!=null)return $"{item.Width} × {item.Height} px   ·   {item.Depth} bit   ·   "+(item.Space switch{
            "linear"=>TextOf("线性"),"sRGB"=>"sRGB","profile"=>TextOf("内嵌色彩配置"),_=>TextOf("色彩空间未知")})+
            (item.Alpha==true?"   ·   Alpha":"");
        var dims=item.XyzMm.Any(v=>v!=null)?string.Join(" × ",item.XyzMm.Select(v=>v?.ToString()??"—"))+" mm":TextOf("物理尺寸未知");
        return dims+"   ·   "+TextOf("三角形")+" "+(item.Triangles?.ToString("N0")??"—")+"   ·   "+
            TextOf("材质槽")+" "+(item.Slots?.ToString()??"—");
    }
    async Task Audit()
    {
        InvalidatePreview();
        StartPage(InspectTab,TextOf("体检与材质"),TextOf("先核对来源和规格。所有材质与命名都是建议，本页不会打开或写入 UE。"));
        if(inputs.Count==0){Message.Text=TextOf("请先添加输入。");return;}
        var scope=Scope();
        var data=await model.ReviewInputsAsync(scope);
        var policy=template!.Policy;
        var rows=new List<(CheckBox Toggle,string Selection)>();
        Message.Text=Summary(data);
        var controls=new WrapPanel();
        DetailArea.Children.Add(controls);
        var review=new StackPanel();
        DetailArea.Children.Add(review);
        DetailArea.Children.Add(Label("UE "+policy.Engine+"   /   "+data.Master,13,"Subtle"));
        foreach(var item in data.Items)
        {
            var panel=Section(DetailArea);
            var header=new DockPanel();
            var label=Label(item.Format+"   "+item.Version,13,"Subtle");
            DockPanel.SetDock(label,Dock.Right);header.Children.Add(label);
            var title=Label(item.Asset.Name,16);
            title.FontWeight=FontWeights.SemiBold;
            header.Children.Add(title);
            panel.Children.Add(header);
            if(item.Skip){panel.Children.Add(Label(TextOf("本次排除"),13,"Subtle"));continue;}
            panel.Children.Add(Label(Measurement(item),13));
            panel.Children.Add(Label(TextOf("引用")+"  "+item.Links+"    ·    "+TextOf("方案")+"  "+item.Plans+
                (item.VerifiedUse?"    ·    "+TextOf("有制作登记"):""),12,"Subtle"));
            foreach(var f in item.Issues)
            {
                string note=WorkshopText.Note(f.Code);
                var value=f.Code=="hint"?WorkshopText.Role(f.Value):f.Value;
                if(f.Code is "incomplete" or "ueEvidence")value=Workspace.FormatStatus(value);
                var tone=f.Severity switch{"block"=>"Warning","warning"=>"Accent","suggest"=>"Ready",_=>"Subtle"};
                panel.Children.Add(Label(WorkshopText.Severity(f.Severity)+"   ·   "+note+(value==""?"":"    "+value),13,tone));
            }
            var details=new StackPanel();
            void Suggest(string note)
            {
                var toggle=new CheckBox{Margin=new Thickness(3,6,4,6),Content=new TextBlock{Text=note,TextWrapping=TextWrapping.Wrap}};
                toggle.Click+=(_,_)=>review.Children.Clear();
                details.Children.Add(toggle);rows.Add((toggle,item.Asset.Name+"   ·   "+note));
            }
            if(item.Parameter!=null)
            {
                string proof=item.Origin switch{"binding"=>TextOf("引用用途"),"manual"=>TextOf("用户指定"),_=>TextOf("名称线索")};
                Suggest(proof+"   ·   "+WorkshopText.Role(item.Usage)+" → "+item.Parameter+"   /   Texture2D");
            }
            for(int i=0;i<item.Suggestions.Length;i++)
            {
                string slot=i<item.Materials.Length?item.Materials[i]:TextOf("材质槽")+" "+(i+1);
                Suggest("#"+(i+1)+"  "+slot+" → "+item.Suggestions[i]);
            }
            foreach(var part in item.References.Where(v=>v.Role!="usage"))
            {
                int slot=Array.IndexOf(WorkshopText.Roles,part.Role);
                var role=WorkshopText.Role(part.Role);
                if(slot<0)details.Children.Add(Label(role+"   ·   "+part.Label+"   ·   "+TextOf("请核实通道映射"),12,"Subtle"));
                else Suggest(role+"   ·   "+part.Label+" → "+policy.Params[slot]+"   /   Texture2D");
            }
            if(details.Children.Count>0)
                panel.Children.Add(new Expander{Header=TextOf("材质建议（逐项勾选）"),Foreground=Paint("Accent"),Content=details,Margin=new Thickness(4,6,4,3)});
        }
        controls.Children.Add(ButtonFor("PreviewMaterials",TextOf("预览已选材质建议"),()=>{
            var selected=rows.Where(r=>r.Toggle.IsChecked==true).Select(r=>r.Selection).ToArray();
            review.Children.Clear();
            if(selected.Length==0){Message.Text=TextOf("展开物件下方的材质建议并勾选要保留的项目。");return Task.CompletedTask;}
            var text=new StringBuilder(TextOf("材质与导入建议 · 未执行引擎写入")).AppendLine().AppendLine(data.Master)
                .AppendLine("UE "+policy.Engine+"   /   "+policy.Label+"   v"+data.Revision);
            foreach(var line in selected)text.AppendLine(line);
            text.AppendLine(TextOf("请在引擎中确认主材质、实际槽位和参数类型。"));
            var approved=text.ToString();
            review.Children.Add(new TextBox{IsReadOnly=true,Text=approved,TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=176,Margin=new Thickness(4)});
            review.Children.Add(Label(TextOf("仅在本机保留以上内容，包含已选择的资产名。"),13,"Subtle"));
            if(data.Blocked==0)review.Children.Add(ButtonFor("SaveMaterials",TextOf("保存本机建议清单"),async()=>{
                if(scope.Picks.SequenceEqual(changes) && template?.Revision==scope.Revision)
                    Message.Text=await model.RecordMaterialsAsync(scope,approved);
                else Message.Text=TextOf("输入已变化，请重新核对变更。");
            },true));
            return Task.CompletedTask;
        }));
    }
    static string Summary(WorkshopAudit data)=>TextOf("已核对")+"  "+data.Items.Length+"   ·   "+TextOf("阻断")+"  "+data.Blocked+
        "   ·   "+TextOf("含未知项")+"  "+data.Unknown+"   ·   "+TextOf("本次排除")+"  "+data.Skipped;
}
