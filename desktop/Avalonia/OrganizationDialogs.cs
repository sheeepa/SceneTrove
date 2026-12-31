using Avalonia.Controls;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed class OrganizationDialogs(Window owner,StudioShell model)
{
    IOrganization Library => model.Organization??throw new ReadFailure("not_available");
    static string[] Terms(string? text) => (text??"").Split([',','，','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
    static string? Clean(string? value) => string.IsNullOrWhiteSpace(value)?null:value.Trim();
    static TextBox Entry(string hint,int maximum=256) => new() { PlaceholderText=hint,MaxLength=maximum };
    static string ShowNotes(AssetNotes n) => string.Join("\n",new[] {
        n.Title,n.Category,n.Description,
        n.Tags.Length>0 ? string.Join("   /   ",n.Tags) : null,
        n.Aliases.Length>0 ? string.Join(", ",n.Aliases.Select(a=>a.Alias+" → "+a.Tag)) : null,
        (n.Color??"")+(n.Rating is int rating?"   "+new string('★',rating):""),
        n.Note,string.Join("\n",n.Fields.Select(f=>$"{f.Name}    {f.Text??f.Number?.ToString()} {f.Unit}"))
    }.Where(s=>!string.IsNullOrWhiteSpace(s)));

    async Task AcceptAsync(EditPreview preview)
    {
        var body=Stack(Text(Say($"即将更改 {preview.Changes.Length} 件物件的库内记录。原件不会改名。",
            $"Update {preview.Changes.Length} library records. Source files will not be renamed.")));
        foreach (var change in preview.Changes)
        {
            var name=(await model.Desk.ResolveAsync(change.Before.Asset.AssetId))?.Asset.Name;
            var title=Text(name??"—");
            title.FontWeight=FontWeight.SemiBold;
            string before=ShowNotes(change.Before),after=ShowNotes(change.After);
            body.Children.Add(title);
            body.Children.Add(Text(Say("更改前","Before")+"    "+(before.Length==0?"—":before),true));
            body.Children.Add(Text(Say("更改后","After")+"    "+(after.Length==0?"—":after)));
        }
        if (await ShowAsync(owner,Say("核对更改","Review changes"),body,model.L.Apply,675,530))
        {
            await Library.ApplyAsync(preview.Operation,default);
            model.Desk.Notify(Say("记录已更新，可从更多菜单撤回。","Updated. Undo this edit from More."));
            await RefreshAsync();
        }
    }

    async Task RefreshAsync()
    {
        if (model.Gallery.CurrentCollection is {} saved)
            await model.Gallery.ShowCollectionAsync(Library,saved,model.Gallery.Segment,false);
    }

    public async Task UndoAsync()
    {
        var book=await Library.ReadAsync([],default);
        if (!book.CanUndo) { model.Inform(Say("没有可撤回的整理记录。","No organizational changes to undo.")); return; }
        if (await AskAsync(owner,model.L.Undo,Say("撤回最近一批元数据或建议处理，保留原件。",
            "Undo the last metadata or suggestion change. Files are unaffected."),model.L.Undo))
        {
            await Library.UndoAsync(book.Version,Guid.NewGuid().ToString("N"),default);
            await RefreshAsync();
        }
    }

    public async Task EditAsync()
    {
        var refs=await model.SelectedReferencesAsync();
        var view=await Library.ReadAsync(refs,default);
        var old=view.Items.Length==1?view.Items[0]:null;
        var summary=old!=null?ShowNotes(old):"";
        var title=Entry(Say("库内显示名","Library title"),160);
        var category=Entry(Say("分类","Category"),128);
        var description=Entry(Say("描述","Description"),4096);
        var add=Entry(Say("添加标签，用 / 表示层级，逗号分隔","Add tags with / for levels, separated by commas"),1024);
        var remove=Entry(Say("移除标签","Remove tags"),1024);
        var target=Entry(Say("目标标签","Target tag"));
        var alias=Entry(Say("为此标签添加别名","New alias"));
        var aliases=Entry(Say("移除别名","Remove aliases"));
        var color=Entry(Say("颜色 #RRGGBB","Color #RRGGBB"),7);
        var rating=new ComboBox { ItemsSource=new[] {Say("保留评分","Keep rating"),Say("清空评分","Clear rating"),
            "★","★★","★★★","★★★★","★★★★★"},SelectedIndex=0,MinWidth=147 };
        var note=Entry(model.L.Notes,4096);
        note.AcceptsReturn=true;
        note.TextWrapping=TextWrapping.Wrap;
        note.MinHeight=63;
        var key=Entry(Say("自定义字段名称","Custom field name"),64);
        var kind=new ComboBox { ItemsSource=new[]{Say("文本","Text"),Say("枚举","Choice"),Say("数值","Number")},SelectedIndex=0 };
        var value=Entry(Say("字段值","Value"),1024);
        var unit=Entry(Say("数值单位，或枚举可选值列表","Unit for a number or allowed choices separated by commas"));
        var delete=Entry(Say("要移除的字段名，逗号分隔","Remove named fields, separated by commas"));
        var clear=new CheckBox { Content=Say("清空未填写的名称、分类、描述、颜色和备注","Clear blank name, category, description, color and notes") };
        var columns=new Grid {ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        columns.Children.Add(target); Grid.SetColumn(alias,1);columns.Children.Add(alias);
        var row=new Grid {ColumnDefinitions=new("*,Auto"),ColumnSpacing=12};
        row.Children.Add(color);Grid.SetColumn(rating,1);row.Children.Add(rating);
        var terms=model.Sheets==null?[]:(await model.Sheets.VocabularyAsync(default)).Terms;
        var content=Stack(Text(Say($"已选 {refs.Length} 件。留空的字段保持原值。",$"{refs.Length} selected. Blank fields keep their previous value.")),
            Text(summary,true),title,category,TermDialogs.Hints(category,terms,true),description,add,TermDialogs.Hints(add,terms,false),remove,columns,aliases,row,note,clear,
            Text(Say("自定义字段","Custom fields")),key,kind,value,unit,delete);
        var error=Text("");
        content.Children.Add(error);
        bool Valid()
        {
            if ((Clean(key.Text)!=null && (Clean(value.Text)==null || kind.SelectedIndex==2 &&
                !decimal.TryParse(value.Text,out _) || kind.SelectedIndex==1 && !Terms(unit.Text).Contains(value.Text))) ||
                (Clean(target.Text)!=null)!=(Clean(alias.Text)!=null))
            {
                error.Text=Say("请核对别名、字段类型或枚举值。","Check the alias, field type and allowed values.");
                return false;
            }
            return true;
        }
        if (!await ShowAsync(owner,model.L.Organize,content,Say("预览更改","Preview changes"),646,773,Valid)) return;
        string? Update(string? input)=>Clean(input)??(clear.IsChecked==true?"":null);
        UserField[] fields=Clean(key.Text) is {} field ? [kind.SelectedIndex switch
        {
            1=>new UserField(field,UserFieldKind.Choice,Text:Clean(value.Text),Choices:Terms(unit.Text)),
            2=>new UserField(field,UserFieldKind.Number,Number:decimal.Parse(value.Text!),Unit:Clean(unit.Text)),
            _=>new UserField(field,UserFieldKind.Text,Text:Clean(value.Text))
        }]:[];
        var patch=new MetadataPatch(Terms(add.Text),Terms(remove.Text),Clean(alias.Text) is {} name ?
            [new TagAlias(target.Text!.Trim(),name)] : [],Terms(aliases.Text),Update(color.Text),
            rating.SelectedIndex==0?null:rating.SelectedIndex-1,Update(note.Text),fields,Terms(delete.Text),
            Update(title.Text),Update(category.Text),Update(description.Text));
        await AcceptAsync(await Library.PreviewAsync(refs,patch,view.Version,default));
    }

    public async Task AnalyzeAsync()
    {
        var models=model.Models??throw new ReadFailure("model_unavailable");
        var refs=await model.SelectedReferencesAsync();
        var view=await Library.ReadAsync(refs,default);
        var open=view.Items.SelectMany(a=>a.Suggestions).Where(s=>s.State==SuggestionState.Pending).ToArray();
        if (open.Length==0)
        {
            var capabilities=await models.StatusAsync(default);
            if(!capabilities.Components.Any(c=>c.Role=="Caption" && c.Enabled))
            {
                model.Inform(Say("当前没有已启用的图片描述组件。可继续手动整理，已有建议仍可核对。",
                    "No caption component is enabled. You can edit manually and review existing suggestions."));
                return;
            }
            if (!await AskAsync(owner,model.L.Analyze,Say(
                $"用已核验的本机组件对 {refs.Length} 件物件生成候选名称、标签与描述。仅写入建议，不改变人工记录或许可。",
                $"Use the verified local caption component to propose names, tags and descriptions for {refs.Length} assets. Human decisions and rights stay intact."),
                Say("生成建议","Generate suggestions"))) return;
            await model.Tasks.RunAsync(model.L.Analyze,async ct=>
                await Library.AnalyzeAsync(models,refs,view.Version,Guid.NewGuid().ToString("N"),ct));
            view=await Library.ReadAsync(refs,default);
            open=view.Items.SelectMany(a=>a.Suggestions).Where(s=>s.State==SuggestionState.Pending).ToArray();
        }
        if (open.Length==0) { model.Inform(Say("没有新的建议。请检查预览和图片描述组件。","No suggestions. Check the images and caption model.")); return; }
        var body=Stack(Text(Say("建议需要人工复核。可逐件采纳、驳回或稍后处理。",
            "Review the suggestions. Accept, reject or defer each item."),true));
        var actions=new List<(SuggestionInput Suggestion,ComboBox Pick)>();
        foreach(var row in open)
        {
            var input=row.Input;
            var tile=await model.Desk.ResolveAsync(input.Asset.AssetId);
            var pick=new ComboBox {ItemsSource=new[]{Say("稍后处理","Later"),Say("采纳","Accept"),Say("驳回","Reject")},SelectedIndex=0};
            body.Children.Add(Text((tile?.Asset.Name??"—")+"     "+input.Model));
            body.Children.Add(Text((input.Title??"")+"\n"+input.Description+"\n"+string.Join(", ",input.Tags??[]),true));
            body.Children.Add(pick);
            actions.Add((input,pick));
        }
        if (!await ShowAsync(owner,model.L.Analyze,body,model.L.Apply)) return;
        var decision=actions.Where(a=>a.Pick.SelectedIndex>0).Select(a=>new SuggestionDecision(a.Suggestion.Asset,
            a.Suggestion.Id,a.Pick.SelectedIndex==1)).ToArray();
        if (decision.Length!=0) await AcceptAsync(await Library.PreviewDecisionAsync(decision,view.Version,default));
    }
}
