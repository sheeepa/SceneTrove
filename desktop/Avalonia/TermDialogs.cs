using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static class TermDialogs
{
    static string Description(VocabularyItem term)
    {
        var pieces=new List<string>{term.Path};
        if(term.Aliases.Length>0)pieces.Add(string.Join(", ",term.Aliases));
        if(term.Color!=null)pieces.Add(term.Color);
        return string.Join("   ·   ",pieces);
    }
    static bool Match(VocabularyItem item,string query)=>item.Path.Contains(query,StringComparison.OrdinalIgnoreCase)
        || item.Aliases.Concat(item.Previous).Any(t=>t.Contains(query,StringComparison.OrdinalIgnoreCase));

    internal static Control Hints(TextBox editor,VocabularyItem[] values,bool category)
    {
        var panel=new WrapPanel();
        void Draw()
        {
            panel.Children.Clear();
            string text=editor.Text??"";
            int pos=category?0:text.LastIndexOfAny([',','，',';','；'])+1;
            var query=text[pos..].Trim();
            var matches=values.Where(t=>t.Category==category && Match(t,query));
            var recent=matches.Take(2);
            var frequent=matches.OrderByDescending(t=>t.Count);
            foreach(var term in recent.Concat(frequent).Distinct().Take(5))
            {
                var pick=Button(term.Path+"  "+term.Count,()=>
                {
                    editor.Text=text[..pos]+term.Path+(category?"":", ");
                    editor.Focus();
                    editor.CaretIndex=editor.Text.Length;
                });
                pick.Margin=new Thickness(0,0,5,4);
                pick.FontSize=12;
                pick.MaxWidth=265;
                ToolTip.SetTip(pick,Description(term));
                panel.Children.Add(pick);
            }
            panel.IsVisible=panel.Children.Count>0;
        }
        editor.TextChanged+=(_,_)=>Draw();
        Draw();
        return panel;
    }

    static ComboBox Choices(params string[] options)=>new()
        {ItemsSource=options,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};

    static Grid Pair(Control left,Control right)
    {
        var grid=new Grid {ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        grid.Children.Add(left);
        Grid.SetColumn(right,1);
        grid.Children.Add(right);
        return grid;
    }

    static async Task<VocabularyEdit?> ChooseAsync(Window owner,VocabularySnapshot snapshot)
    {
        var kind=Choices(Say("标签","Tags"),Say("分类","Categories"));
        var sort=Choices(Say("按使用数","By usage"),Say("按路径","By path"),Say("最近整理优先","Recent edits first"));
        var filter=new TextBox {PlaceholderText=Say("筛选路径或别名","Find a path or alias"),MaxLength=256};
        var actions=Choices(Say("添加或修改","Add or edit"),Say("改名或移动分支","Rename or move branch"),
            Say("合并到已有路径","Merge into existing path"),Say("导入 JSON","Import JSON"),
            Say("导出 JSON","Export JSON"),Say("撤销上次词表更改","Undo last vocabulary change"));
        var list=new ListBox {Height=Math.Clamp(owner.Bounds.Height-462,94,240)};
        var path=new TextBox {PlaceholderText=Say("完整路径，用 / 分级","Full path, with / between levels"),MaxLength=256};
        var target=new TextBox {PlaceholderText=Say("目标完整路径","Destination path"),MaxLength=256};
        var aliases=new TextBox {PlaceholderText=Say("库级别名，用逗号分隔","Library aliases separated by commas"),MaxLength=2048};
        var color=new TextBox {PlaceholderText=Say("标签颜色 #RRGGBB","Tag color #RRGGBB"),MaxLength=7};
        var details=Pair(aliases,color);
        var hint=Text("",true);
        var selection=Text("",true);
        VocabularyItem[] rows=[];
        void UpdateList()
        {
            var set=snapshot.Terms.Where(t=>t.Category==(kind.SelectedIndex==1) && Match(t,filter.Text?.Trim()??""));
            rows=(sort.SelectedIndex switch
            {
                0=>set.OrderByDescending(t=>t.Count).ThenBy(t=>t.Path),
                1=>set.OrderBy(t=>t.Path),
                _=>set
            }).ToArray();
            list.ItemsSource=rows.Select(t=>t.Count.ToString().PadLeft(3)+"     "+Description(t)).ToArray();
            selection.Text=Say($"可见使用数 · 计入下级，{rows.Length} 条路径",$"Visible uses include children · {rows.Length} paths");
        }
        void UpdateMode()
        {
            int i=actions.SelectedIndex;
            path.IsVisible=i<3;
            details.IsVisible=i==0 && kind.SelectedIndex==0;
            target.IsVisible=i is 1 or 2;
            hint.Text=i switch
            {
                0=>kind.SelectedIndex==1?Say("新建分类时输入完整路径。","Enter a full path to add a category."):
                    Say("选中条目可修改。别名和颜色留空会清除现值。","Select an entry to edit. Empty aliases or color clear their values."),
                1 or 2=>Say("子级一起调整。原件和个人整理记录保持原样。","Children follow. Originals and personal records stay in place."),
                5=>snapshot.CanUndo?Say("撤回上一次词表更新。","Revert the last vocabulary update."):Say("没有可撤销的词表更改。","No vocabulary change to undo."),
                _=>Say("交换全库分类与标签，含库级别名和颜色。","Exchange library categories, tags, library aliases and colors.")
            };
        }
        list.SelectionChanged+=(_,_)=>
        {
            if(list.SelectedIndex<0 || list.SelectedIndex>=rows.Length)return;
            var term=rows[list.SelectedIndex];
            path.Text=term.Path;
            aliases.Text=string.Join(", ",term.Aliases);
            color.Text=term.Color;
        };
        filter.TextChanged+=(_,_)=>UpdateList();
        kind.SelectionChanged+=(_,_)=>{path.Text=aliases.Text=color.Text=target.Text=null;UpdateList();UpdateMode();};
        actions.SelectionChanged+=(_,_)=>UpdateMode();
        sort.SelectionChanged+=(_,_)=>UpdateList();
        UpdateList();
        UpdateMode();
        selection.VerticalAlignment=VerticalAlignment.Center;
        var panel=Stack(Pair(kind,sort),Pair(filter,selection),list,actions,path,target,details,hint);
        panel.Spacing=7;
        if(!await ShowAsync(owner,Say("分类与标签词表","Categories and tags"),panel,Say("预览更改","Preview changes"),
            680,715,()=>actions.SelectedIndex switch
            {
                5=>snapshot.CanUndo,3 or 4=>true,
                _=>!string.IsNullOrWhiteSpace(path.Text) && (actions.SelectedIndex==0 || !string.IsNullOrWhiteSpace(target.Text))
            }))return null;
        string mode=new[]{"set","move","merge","import","export","undo"}[actions.SelectedIndex];
        string? file=mode switch
        {
            "import"=>await FileAsync(owner,Say("导入词表","Import vocabulary"),"*.json"),
            "export"=>await FolderAsync(owner,Say("选择独立导出位置","Choose a separate destination")),
            _=>null
        };
        if(mode is "import" or "export" && file==null)return null;
        if(mode!="set" || kind.SelectedIndex==1)return new(mode,path.Text??"",kind.SelectedIndex==1,target.Text,File:file);
        var names=(aliases.Text??"").Split([',','，',';','；'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        return new(mode,path.Text!,Aliases:names,Color:color.Text);
    }

    static Control Term(VocabularyItem? value,bool export)
    {
        if(value==null)return Text("—",true);
        var label=Text(Description(value));
        var summary=value.Category?Say("分类","Category"):Say("标签","Tag");
        if(!export)summary+="   ·   "+value.Count;
        var row=Stack(Text(summary,true),label);
        row.Spacing=2;
        if(!export && value.Previous.Length!=0)row.Children.Add(Text(Say("曾用路径   ","Former paths   ")+string.Join(", ",value.Previous),true));
        if(value.Color!=null)row.Children.Insert(0,new Border {Height=3,Width=48,HorizontalAlignment=HorizontalAlignment.Left,
            Background=Brush.Parse(value.Color)});
        return row;
    }

    public static async Task<string?> OpenAsync(Window owner,StudioShell model,string? client=null)
    {
        var app=model.Sheets??throw new ReadFailure("not_available");
        try
        {
            var snapshot=await app.VocabularyAsync(default);
            if(await ChooseAsync(owner,snapshot) is not {} change)return null;
            if(change is {Action:"set",Category:false})
            {
                var given=(change.Aliases??[]).Append(change.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var overlaps=snapshot.Terms.Where(t=>!t.Category && !StringComparer.OrdinalIgnoreCase.Equals(t.Path,change.Path) &&
                    (given.Contains(t.Path) || t.Previous.Concat(t.Aliases).Any(given.Contains))).ToArray();
                if(overlaps.Length!=0)
                {
                    var conflict=Stack(Text(Say("请核对下列路径并分别调整，未自动合并。","Review these paths and edit them separately. No terms were merged.")),
                        Text(change.Path));
                    foreach(var term in overlaps)conflict.Children.Add(Term(term,false));
                    await ShowAsync(owner,Say("别名或路径冲突","Alias or path conflict"),conflict);
                    return null;
                }
            }
            var plan=await app.PreviewVocabularyAsync(snapshot.Version,change,default,client);
            bool export=plan.Action=="export";
            var review=Stack(Text(export?Say($"导出 {plan.Affected} 条路径，不含使用次数和历史。",$"Export {plan.Affected} paths without counts or history."):
                Say($"变更 {plan.Changes.Length} 项，关联 {plan.Affected} 件可见物件。",$"{plan.Changes.Length} changes covering {plan.Affected} visible items.")));
            if(client!=null)review.Children.Add(Text(Say("仅委托本次操作，配对码   ","One approved operation · pairing code   ")+client));
            if(plan.File!=null)review.Children.Add(Text(plan.File+"\nSHA-256   "+plan.Digest,true));
            if(!export)review.Children.Add(Pair(Text(Say("当前值","Current")),Text(Say("确认后","Proposed"))));
            foreach(var delta in plan.Changes)
                review.Children.Add(export?Term(delta.After,true):Pair(Term(delta.Before,false),Term(delta.After,false)));
            if(!await ShowAsync(owner,Say("核对词表","Review vocabulary"),review,client!=null?Say("批准一次","Approve once"):
                export?Say("确认导出","Export"):Say("确认更新","Apply"),720,510))return null;
            if(client==null)
            {
                await app.ApplyAsync(plan.Ticket,default);
                await model.Desk.PollAsync();
                if(!export && model.Gallery.CurrentCollection is {} saved)
                    await model.Gallery.ShowCollectionAsync(model.Organization!,saved,model.Gallery.Segment,false);
                model.Desk.Notify(export?Say("导出已核验   ","Export verified   ")+plan.File:Say("词表已更新。","Vocabulary updated."));
            }
            return plan.Ticket;
        }
        catch(ReadFailure e)
        {
            model.Inform(e.Code switch
            {
                "alias_conflict"=>Say("别名或旧路径有多种含义。请核对完整路径并消除冲突。","Ambiguous alias or former path. Check full paths before retrying."),
                "invalid_destination"=>Say("移动需要新路径，合并需要已有路径。","Move to a new path or merge into an existing one."),
                "color_conflict"=>Say("请先统一两个标签的颜色。","Choose the same color on both tags before merging."),
                "no_changes"=>Say("词表没有变化。","No changes to apply."),
                "invalid_sheet" or "invalid_input"=>Say("请检查标签、颜色、层级或 JSON 结构。","Check the labels, colors, hierarchy or JSON structure."),
                _=>ExchangeDialogs.Problem(e.Code)
            });
            return null;
        }
    }
}
