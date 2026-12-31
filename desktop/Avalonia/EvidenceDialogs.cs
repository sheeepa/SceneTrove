using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static class EvidenceDialogs
{
    public static string Reason(string code)
    {
        if (code.StartsWith("Not.",StringComparison.Ordinal))
            return Say("排除条件 · ","Excluded by ")+Reason(code[4..]);
        return code switch
        {
            "WidthAtMost" or "WidthAtLeast"=>Say("宽度 X","Width X"),
            "DepthAtMost" or "DepthAtLeast"=>Say("深度 Y","Depth Y"),
            "HeightAtMost" or "HeightAtLeast"=>Say("高度 Z","Height Z"),
            "TrianglesAtMost" or "TrianglesAtLeast"=>Say("三角面数","Triangles"),
            "SlotsAtLeast" or "SlotsAtMost"=>Say("材质槽","Material slots"),
            "MissingReferencesAtMost" or "MissingReferencesAtLeast"=>Say("缺失依赖","Missing dependencies"),
            "LicenseVerified"=>Say("使用许可","Usage rights"),
            "KindEquals"=>Say("物件类型","Type"),
            "Tag"=>Say("标签或别名","Tag or alias"),
            "NameContains"=>Say("名称","Name"),
            "CategoryEquals"=>Say("分类","Category"),
            "CategoryUnder"=>Say("分类及下级","Category tree"),
            "RatingAtLeast" or "RatingAtMost"=>Say("评分","Rating"),
            "ColorEquals"=>Say("颜色","Color"),
            "NoteContains"=>Say("备注","Notes"),
            "FieldEquals" or "FieldAtMost" or "FieldAtLeast"=>Say("自定义字段","Custom field"),
            "Favorite"=>Say("收藏","Favorite"),
            "Whole" or "FormEquals"=>Say("整件与部件","Object or part"),
            "VisualExclusion"=>Say("外观排除需要看图确认","Check excluded details visually"),
            "revision" or "not_available"=>Say("修订或来源已变化","Revision or source changed"),
            _=>Say("条件未确认","Unconfirmed condition")
        };
    }

    public static string Status(EvidenceDecision result) => result switch
    {
        EvidenceDecision.Match=>Say("符合","Matches"),
        EvidenceDecision.NeedsReview=>Say("待核对","Needs review"),
        EvidenceDecision.Stale=>Say("引用已失效","Stale"),
        EvidenceDecision.Alternative=>Say("仅作备选","Alternative"),
        _=>Say("不符合","Excluded")
    };

    static string Readings(OrganizationHit hit)
    {
        string N(int? n) => n?.ToString()??"?";
        return $"X × Y × Z    {N(hit.WidthMm)} × {N(hit.DepthMm)} × {N(hit.HeightMm)} mm     "+
            Say("三角面 ","Triangles ")+(hit.Triangles?.ToString("N0")??"?")+"     "+
            Say("材质槽 ","Slots ")+N(hit.MaterialSlots)+"     "+Say("缺失依赖 ","Missing ")+N(hit.MissingReferences);
    }

    public static async Task ReviewAsync(Window owner,StudioShell shell)
    {
        if (shell.Organization is not {} service) return;
        var refs=await shell.SelectedReferencesAsync();
        var width=new TextBox {PlaceholderText=Say("最大宽度 X","Max width X"),Width=138};
        var depth=new TextBox {PlaceholderText=Say("最大深度 Y","Max depth Y"),Width=138};
        var height=new TextBox {PlaceholderText=Say("最大高度 Z","Max height Z"),Width=138};
        var unit=new ComboBox { ItemsSource=new[]{"mm","cm","m","in","ft"},SelectedIndex=0, Width=84 };
        var triangles=new TextBox {PlaceholderText=Say("三角面上限","Maximum triangles"),Width=205};
        var slots=new TextBox {PlaceholderText=Say("材质槽下限","Minimum material slots"),Width=215};
        var complete=new CheckBox { Content=Say("要求已知依赖齐全","Require complete dependencies"),IsChecked=true };
        var rights=new CheckBox { Content=Say("要求已确认使用许可","Require verified usage rights"),IsChecked=true };
        var whole=new CheckBox { Content=Say("只考虑完整物件","Require a complete object") };
        var visual=new TextBox { PlaceholderText=Say("需要看图排除的特征（可选）","Visual exclusions to review (optional)") };
        var note=Text(Say("只检查勾选或填写的条件。缺少读数、未知单位或许可不明都会单列待核。","Only filled conditions apply. Unknown units, missing readings or unverified permissions require review."),true);
        var alert=Text("");
        var conditions=new List<AssetCondition>();
        bool Validate()
        {
            conditions.Clear();
            foreach (var (box,op,physical) in new[]{(width,ConditionOp.WidthAtMost,true),(depth,ConditionOp.DepthAtMost,true),
                (height,ConditionOp.HeightAtMost,true),(triangles,ConditionOp.TrianglesAtMost,false),(slots,ConditionOp.SlotsAtLeast,false)})
            {
                if (string.IsNullOrWhiteSpace(box.Text))continue;
                if (!decimal.TryParse(box.Text,out var n) || n<=0 || !physical && n%1!=0)
                {
                    alert.Text=Say("尺寸应为正数，面数与槽数应为正整数。","Use positive lengths and whole positive counts.");
                    return false;
                }
                conditions.Add(new(op,Number:n,Unit:physical?(string?)unit.SelectedItem:null));
            }
            if(complete.IsChecked==true) conditions.Add(new(ConditionOp.MissingReferencesAtMost,Number:0));
            if(rights.IsChecked==true) conditions.Add(new(ConditionOp.LicenseVerified));
            if(whole.IsChecked==true) conditions.Add(new(ConditionOp.Whole));
            if(!string.IsNullOrWhiteSpace(visual.Text)) conditions.Add(new(ConditionOp.VisualExclusion,visual.Text.Trim()));
            if(conditions.Count!=0)return true;
            alert.Text=Say("请选择至少一项条件。","Choose at least one condition.");
            return false;
        }
        var form=Stack(note,Line(width,depth,height,unit),Line(triangles,slots),complete,rights,whole,visual,alert);
        if(!await ShowAsync(owner,shell.L.Evidence,form,Say("开始核对","Check selection"),655,530,Validate))return;
        var result=await service.ReviewAsync(refs,new(ConditionOp.All,Children:conditions.ToArray()),default);
        var tabs=new ComboBox{ItemsSource=Enum.GetValues<EvidenceDecision>().Select(kind=>
            $"{Status(kind)}   {result.Rows.Count(h=>h.Decision==kind)}").ToArray()};
        var rows=Stack();
        void Display()
        {
            rows.Children.Clear();
            if(tabs.SelectedIndex<0)return;
            foreach(var hit in result.Rows.Where(r=>r.Decision==(EvidenceDecision)tabs.SelectedIndex))
            {
                var label=Text(hit.Decision==EvidenceDecision.Stale?Status(hit.Decision):hit.Name);
                label.FontWeight=FontWeight.SemiBold;
                rows.Children.Add(label);
                if(hit.Decision!=EvidenceDecision.Stale)rows.Children.Add(Text(Readings(hit),true));
                if(hit.Reasons.Length>0) rows.Children.Add(Text(string.Join("   ·   ",hit.Reasons.Select(Reason))));
                rows.Children.Add(new Border{Height=1,Background=Brush.Parse("#3E3E41")});
            }
        }
        tabs.SelectionChanged+=(_,_)=>Display();
        tabs.SelectedIndex=(int)result.Rows.Min(i=>i.Decision);
        await ShowAsync(owner,shell.L.Evidence,Stack(tabs,rows),width:724,height:540);
    }
}
