using Avalonia.Controls;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed class CollectionDialogs(Window owner,StudioShell model)
{
    IOrganization Library => model.Organization??throw new ReadFailure("not_available");

    static readonly (ConditionOp Op,string Chinese,string English)[] Types =
    [
        (ConditionOp.Tag,"标签或别名","Tag or alias"),(ConditionOp.NameContains,"名称包含","Name contains"),
        (ConditionOp.KindEquals,"物件类型","Type"),(ConditionOp.FormEquals,"组成","Object or part"),
        (ConditionOp.CategoryEquals,"分类","Category"),(ConditionOp.CategoryUnder,"分类及下级","Category tree"),
        (ConditionOp.NoteContains,"备注包含","Notes contain"),
        (ConditionOp.RatingAtLeast,"评分 ≥","Rating ≥"),(ConditionOp.ColorEquals,"颜色","Color"),
        (ConditionOp.WidthAtMost,"宽度 ≤","Width ≤"),(ConditionOp.DepthAtMost,"深度 ≤","Depth ≤"),
        (ConditionOp.HeightAtMost,"高度 ≤","Height ≤"),(ConditionOp.HeightAtLeast,"高度 ≥","Height ≥"),
        (ConditionOp.TrianglesAtMost,"三角面 ≤","Triangles ≤"),(ConditionOp.SlotsAtLeast,"材质槽 ≥","Material slots ≥"),
        (ConditionOp.MissingReferencesAtMost,"断链数 ≤","Broken links ≤"),(ConditionOp.Favorite,"已收藏","Favorite"),
        (ConditionOp.LicenseVerified,"使用许可已核实","License verified"),(ConditionOp.Whole,"完整物件","Whole object"),
        (ConditionOp.FieldEquals,"自定义文本等于","Custom text equals"),(ConditionOp.FieldAtMost,"自定义数值 ≤","Custom value ≤"),
        (ConditionOp.FieldAtLeast,"自定义数值 ≥","Custom value ≥"),(ConditionOp.VisualExclusion,"外观排除待核","Visual exclusion")
    ];

    sealed class Row
    {
        readonly ComboBox type=new() {ItemsSource=Types.Select(t=>Say(t.Chinese,t.English)).ToArray(),SelectedIndex=0,Width=174};
        readonly TextBox value=new(){PlaceholderText=Say("条件值","Value"),Width=188};
        readonly TextBox unit=new(){PlaceholderText=Say("单位","Unit"),Width=85};
        readonly TextBox field=new(){PlaceholderText=Say("字段名","Field"),Width=160};
        readonly ComboBox category=new() { Width=188 };
        readonly CheckBox exclude=new(){Content=Say("排除","Not")};
        public StackPanel View { get; }
        ConditionOp Op=>Types[type.SelectedIndex].Op;
        public Row(Action<Row> remove)
        {
            var fields=new WrapPanel();
            foreach(Control c in new Control[]{type,field,value,category,unit,exclude,Button("×",()=>remove(this))})
            {
                c.Margin=new(0,3,7,3);
                fields.Children.Add(c);
            }
            View=Stack(fields);
            type.SelectionChanged+=(_,_)=>Update();
            Update();
        }
        bool Physical=>Op is ConditionOp.WidthAtMost or ConditionOp.DepthAtMost or ConditionOp.HeightAtMost or ConditionOp.HeightAtLeast;
        void Update()
        {
            if(type.SelectedIndex<0)return;
            category.IsVisible=Op is ConditionOp.KindEquals or ConditionOp.FormEquals;
            if (category.IsVisible)
            {
                category.ItemsSource=Op==ConditionOp.KindEquals ? new[]{Say("静态网格","Static mesh"),Say("组合蓝图","Blueprint"),
                    Say("三维模型","Model"),Say("独立图片","Image")} : new[]{Say("整件","Whole"),Say("部件","Part")};
                category.SelectedIndex=0;
            }
            value.IsVisible=!category.IsVisible && Op is not (ConditionOp.Whole or ConditionOp.LicenseVerified or ConditionOp.Favorite);
            field.IsVisible=Op is ConditionOp.FieldEquals or ConditionOp.FieldAtLeast or ConditionOp.FieldAtMost;
            unit.IsVisible=Physical || field.IsVisible && Op!=ConditionOp.FieldEquals;
            unit.Text=Physical?"mm":"";
        }
        public AssetCondition Read()
        {
            var name=field.IsVisible?field.Text?.Trim():null;
            var text=value.Text?.Trim();
            var measure=unit.IsVisible && !string.IsNullOrWhiteSpace(unit.Text)?unit.Text.Trim():null;
            bool numeric=Physical || Op is ConditionOp.FieldAtMost or ConditionOp.FieldAtLeast or
                ConditionOp.RatingAtLeast or ConditionOp.TrianglesAtMost or ConditionOp.SlotsAtLeast or ConditionOp.MissingReferencesAtMost;
            decimal number=0;
            if (numeric && !decimal.TryParse(text,out number)) throw new ReadFailure("invalid_condition");
            if (category.IsVisible)
            {
                var names=Op==ConditionOp.KindEquals?new[]{"staticMesh","blueprint","model","image"}:new[]{"whole","part"};
                text=names[category.SelectedIndex];
            }
            var term=new AssetCondition(Op,(category.IsVisible || value.IsVisible) && !numeric ? text : null,numeric?number:null,measure,name);
            return exclude.IsChecked==true?new(ConditionOp.Not,Children:[term]):term;
        }
    }

    public async Task BuildAsync()
    {
        var state=await Library.ReadAsync([],default);
        var name=new TextBox { PlaceholderText=Say("保存为智能集合，留空则仅筛选一次","Optional name to save as a smart collection"),MaxLength=128 };
        var all=new ComboBox { ItemsSource=new[]{Say("满足全部条件","Match all"),Say("满足任一条件","Match any")},SelectedIndex=0 };
        var pack=model.Desk.Filter.Pack;
        var restrict=new CheckBox { Content=Say("仅当前包","This pack only")+"  "+pack?.Name, IsVisible=pack!=null,IsChecked=pack!=null };
        var elements=Stack();
        var rows=new List<Row>();
        void Add()
        {
            if (rows.Count>=32) return;
            var row=new Row(r=>{if(rows.Count>1) {rows.Remove(r);elements.Children.Remove(r.View);}});
            rows.Add(row);
            elements.Children.Add(row.View);
        }
        Add();
        var body=Stack(Line(all,restrict),elements,Button(Say("+ 条件","+ Condition"),Add),name,
            Text(Say("长度支持 mm、cm、m、in 和 ft。缺少依据的物件会单独列出。","Use mm, cm, m, in or ft. Missing evidence is listed separately."),true));
        if (!await ShowAsync(owner,model.L.Conditions,body,model.L.Apply,780,572))return;
        var condition=new AssetCondition(all.SelectedIndex==0?ConditionOp.All:ConditionOp.Any,Children:rows.Select(r=>r.Read()).ToArray());
        string? label=name.Text?.Trim();
        var definition=new SmartCollection(Guid.NewGuid().ToString("N"),string.IsNullOrEmpty(label)?model.L.Conditions:label,
            condition,restrict.IsChecked==true && pack!=null?[pack.PackId]:null);
        if (!string.IsNullOrEmpty(label))
            await Library.SaveCollectionAsync(definition,state.CollectionVersion,Guid.NewGuid().ToString("N"),default);
        await ResultsAsync(definition);
    }

    async Task ResultsAsync(SmartCollection definition)
    {
        var result=await Library.EvaluateAsync(definition,default);
        var groups=new[]
        {
            (EvidenceDecision.Match,Say("符合","Matches")),
            (EvidenceDecision.NeedsReview,Say("待核对","Needs review")),
            (EvidenceDecision.Alternative,Say("备选","Alternatives")),
            (EvidenceDecision.Excluded,Say("不符合","Excluded"))
        };
        var pick=new ComboBox { ItemsSource=groups.Select(g=>g.Item2+"   "+result.Rows.Count(r=>r.Decision==g.Item1)).ToArray(), SelectedIndex=0 };
        var example=Text("");
        void Refresh()
        {
            if (pick.SelectedIndex<0)return;
            example.Text=string.Join("\n",result.Rows.Where(r=>r.Decision==groups[pick.SelectedIndex].Item1).Take(12)
                .Select(r=>r.Name+"     "+string.Join(" / ",r.Reasons.Select(EvidenceDialogs.Reason))));
        }
        pick.SelectionChanged+=(_,_)=>Refresh();
        Refresh();
        if (await ShowAsync(owner,definition.Name,Stack(pick,example),Say("在图库中查看","View in gallery"),625,480)
            && pick.SelectedIndex>=0)
        {
            model.CloseInspector();
            model.Desk.ClearSelection();
            model.EditingFilters=false;
            await model.Gallery.ShowCollectionAsync(Library,definition,groups[pick.SelectedIndex].Item1);
        }
    }

    public async Task OpenAsync()
    {
        var state=await Library.ReadAsync([],default);
        if (state.Collections.Length==0) { await BuildAsync(); return; }
        var menu=new ListBox {ItemsSource=state.Collections.Select(c=>c.Name).ToArray(),SelectedIndex=0,MaxHeight=310};
        var operation=new ComboBox {ItemsSource=new[]{Say("查看当前结果","View results"),Say("新建集合","New collection"),
            Say("移除集合定义","Remove saved filter")},SelectedIndex=0};
        if (!await ShowAsync(owner,model.L.Collections,Stack(menu,operation),model.L.OK))return;
        if (operation.SelectedIndex==1) { await BuildAsync(); return; }
        if(menu.SelectedIndex<0)return;
        var selected=state.Collections[menu.SelectedIndex];
        if (operation.SelectedIndex==0) await ResultsAsync(selected);
        else if (await AskAsync(owner,selected.Name,Say("只移除集合定义。原件和固定方案保留。","Remove the filter. Keep files and fixed plans."),model.L.OK))
        {
            await Library.DeleteCollectionAsync(selected.Id,state.CollectionVersion,Guid.NewGuid().ToString("N"),default);
            if(model.Gallery.CurrentCollection?.Id==selected.Id) await model.NavigateAsync("all");
        }
    }
}
