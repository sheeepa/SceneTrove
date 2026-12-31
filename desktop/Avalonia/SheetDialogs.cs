using Avalonia.Controls;
using Avalonia.Layout;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static class SheetDialogs
{
    static readonly string[] Columns=["","library_id","asset_id","revision","name","title","category","tags","aliases",
        "rating","color","description","note","fields","clear"];
    static string[] Labels()=>[Say("跳过","Skip"),Say("库编号","Library ID"),Say("资产编号","Asset ID"),
        Say("修订","Revision"),Say("原名","Original name"),Say("展示名","Display name"),Say("主分类","Category"),
        Say("标签","Tags"),Say("别名","Aliases"),Say("评分","Rating"),Say("标记颜色","Color label"),
        Say("描述","Description"),Say("备注","Note"),Say("自定义属性","Custom fields"),Say("清空指定字段","Clear fields")];

    public static async Task<string?> OpenAsync(Window owner,StudioShell model,string? client=null)
    {
        var exchange=model.Sheets??throw new ReadFailure("not_available");
        var selected=await model.SelectedReferencesAsync();
        var modes=new ComboBox {SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{Say("导出 CSV 表格","Export CSV"),Say("导出 JSON 记录","Export JSON"),
                Say("从 CSV 或 JSON 导入","Import CSV or JSON")}};
        var options=Stack(Text(Say($"已选 {selected.Length} 件，仅读写个人整理字段。",$"{selected.Length} selected. Personal metadata only.")),
            modes,Text(Say("导出含库内编号和备注。导入时核对修订、字段与差异。不写入原件，不授予使用许可。",
                "Exports include library IDs and notes. Review revisions, mapping and differences before import. Original files and usage rights stay unchanged."),true));
        if(!await ShowAsync(owner,Say("整理资料交换","Metadata exchange"),options,Say("选择位置","Choose location"),605,330))return null;
        try
        {
            SheetPreview? preview;
            if(modes.SelectedIndex==2)
            {
                var path=await FileAsync(owner,Say("选择 UTF-8 表格","Choose a UTF-8 file"),"*.csv","*.json");
                if(path==null)return null;
                preview=await MapAsync(owner,exchange,path,selected,client);
            }
            else
            {
                var parent=await FolderAsync(owner,Say("选择独立导出位置","Choose a separate destination"));
                if(parent==null)return null;
                preview=await exchange.PreviewExportAsync(modes.SelectedIndex==0?"csv":"json",parent,selected,default,client);
            }
            if(preview==null || !await ConfirmAsync(owner,model,preview,client))return null;
            if(client==null)
            {
                await exchange.ApplyAsync(preview.Ticket,default);
                await model.Desk.PollAsync();
                if(preview.Import && model.Gallery.CurrentCollection is {} saved)
                    await model.Gallery.ShowCollectionAsync(model.Organization!,saved,model.Gallery.Segment,false);
                model.Desk.Notify(preview.Import?Say("已导入。可从更多菜单撤回上次整理。","Imported. Use More to undo this edit."):
                    Say("已核验导出文件   ","Verified export   ")+preview.File);
            }
            return preview.Ticket;
        }
        catch(ReadFailure failure)
        {
            model.Inform(failure.Code switch
            {
                "ambiguous_asset"=>Say("选区有同名物件。请缩小选区或使用资产编号和修订。","Names are ambiguous. Narrow the selection or use asset ID and revision."),
                "duplicate_asset"=>Say("同一物件出现多次。请合并对应行。","The same item occurs twice. Combine its rows first."),
                "incompatible_unit" or "incompatible_field"=>Say("字段类型或单位不兼容。","Incompatible field type or unit."),
                "alias_conflict"=>Say("别名与已有标签或别名冲突。","Alias conflicts with another alias or tag."),
                "identity_required"=>Say("需要原名或完整的资产编号和修订。","Map a name or both asset ID and revision."),
                "invalid_sheet" or "invalid_input"=>Say("请检查编码、列名、字段格式与重复映射。","Check encoding, headers, value formats and duplicate mappings."),
                "limit_exceeded"=>Say("最多 128 行，文件与整理记录各不超过 4 MiB。","Use up to 128 rows. The file and metadata each have a 4 MiB limit."),
                "no_changes"=>Say("没有需要更改的字段。","No changes to apply."),
                _=>ExchangeDialogs.Problem(failure.Code)
            });
            return null;
        }
    }

    internal static async Task<SheetPreview?> MapAsync(Window owner,IMetadataExchange service,string file,
        AssetReference[] selected,string? client)
    {
        var inspection=await service.InspectAsync(file,default);
        var body=Stack(Text(Say($"文件共 {inspection.Rows} 行，选区有 {selected.Length} 件。仅匹配选区。",
            $"{inspection.Rows} rows · {selected.Length} selected. Only this selection can be changed.")),
            Text(Say("空白保留旧值。标签按追加处理。已识别的库编号、资产编号和修订不能跳过。未匹配、同名或重复时整批停止。",
                "Blanks keep previous values. Tags are appended. Identity columns are fixed. Unmatched, ambiguous or duplicate rows stop the batch."),true));
        var fields=inspection.Columns.Select(c=>
        {
            var line=new Grid {ColumnDefinitions=new ColumnDefinitions("*,*"),ColumnSpacing=20};
            var label=Text(c.Column);
            label.VerticalAlignment=VerticalAlignment.Center;
            line.Children.Add(label);
            var combo=new ComboBox {ItemsSource=Labels(),SelectedIndex=Math.Max(0,Array.IndexOf(Columns,c.Field)),
                IsEnabled=c.Field is not ("library_id" or "asset_id" or "revision"),HorizontalAlignment=HorizontalAlignment.Stretch};
            Grid.SetColumn(combo,1);line.Children.Add(combo);
            body.Children.Add(line);
            return combo;
        }).ToArray();
        if(!await ShowAsync(owner,Say("映射表格字段","Map columns"),body,Say("预览更改","Preview changes"),650,540))return null;
        var mapped=inspection.Columns.Select((c,i)=>c with {Field=fields[i].SelectedIndex<=0?null:Columns[fields[i].SelectedIndex]}).ToArray();
        return await service.PreviewImportAsync(inspection.Ticket,mapped,selected,default,client);
    }

    static Control Changes(MetadataDifference change)
    {
        var before=change.Before;
        var after=change.After;
        var panel=new StackPanel {Spacing=7};
        static string Render(string? value)=>string.IsNullOrWhiteSpace(value)?Say("空","Empty"):value;
        void Delta(string field,string? oldValue,string? newValue)
        {
            if(oldValue==newValue)return;
            var line=new Grid {ColumnDefinitions=new ColumnDefinitions("106,*,24,*"),ColumnSpacing=7};
            var cells=new[]{Text(field,true),Text(Render(oldValue),true),Text("→",true),Text(Render(newValue))};
            for(int i=0;i<cells.Length;i++){Grid.SetColumn(cells[i],i);line.Children.Add(cells[i]);}
            panel.Children.Add(line);
        }
        static string? Manual(AssetNotes row,string key,string? text)=>text??
            (row.ManualFields?.Contains(key)==true?Say("已明确清空","Cleared"):null);
        static string Names(string[] labels)=>string.Join(" · ",labels);
        static string Aliases(AssetNotes row)=>Names(row.Aliases.Select(a=>a.Alias+" → "+a.Tag).ToArray());
        static string Fields(AssetNotes row)=>string.Join("\n",row.Fields.Select(f=>f.Name+"   "+(f.Text??f.Number?.ToString())+" "+f.Unit));
        Delta(Say("展示名","Title"),Manual(before,"title",before.Title),Manual(after,"title",after.Title));
        Delta(Say("主分类","Category"),Manual(before,"category",before.Category),Manual(after,"category",after.Category));
        Delta(Say("标签","Tags"),Names(before.Tags),Names(after.Tags));
        Delta(Say("别名","Aliases"),Aliases(before),Aliases(after));
        Delta(Say("评分","Rating"),before.Rating?.ToString(),after.Rating?.ToString());
        Delta(Say("标记颜色","Color"),before.Color,after.Color);
        Delta(Say("描述","Description"),Manual(before,"description",before.Description),Manual(after,"description",after.Description));
        Delta(Say("备注","Note"),before.Note,after.Note);
        Delta(Say("属性","Fields"),Fields(before),Fields(after));
        return panel;
    }

    internal static async Task<bool> ConfirmAsync(Window owner,StudioShell model,SheetPreview plan,string? client)
    {
        var review=Stack(Text(plan.File),Text($"SHA-256   {plan.Digest}",true));
        if(client!=null)review.Children.Add(Text(Say("只委托本次交换，配对码   ","One approved exchange · pairing code   ")+client));
        if(plan.Import)
        {
            review.Children.Add(Text(Say($"将更新 {plan.Count} 件物件。",$"Update {plan.Count} items.")));
            foreach(var row in plan.Differences)
            {
                var item=(await model.Desk.ResolveAsync(row.Before.Asset.AssetId))?.Asset;
                if(item==null || item.Rev!=row.Before.Asset.Revision)throw new ReadFailure("stale_snapshot");
                review.Children.Add(Text(item.Name+"    "+item.AssetId[..8]));
                review.Children.Add(Changes(row));
            }
        }
        else review.Children.Add(Text(Say($"将保存 {plan.Count} 件的整理资料，可能含私人备注。文件未加密。",
            $"Save metadata for {plan.Count} items, including any private notes. The file is unencrypted.")));
        if(!plan.Import)review.Children.Add(new ListBox {ItemsSource=plan.Names,MaxHeight=225});
        return await ShowAsync(owner,Say("确认资料交换","Confirm exchange"),review,client!=null?
            Say("批准一次","Approve once"):plan.Import?Say("确认导入","Import"):Say("确认导出","Export"),710,520);
    }
}
