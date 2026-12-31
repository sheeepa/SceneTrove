using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Layout;
using SceneTrove.ApplicationContracts;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static class QualityDialogs
{
    static readonly string[] Fields=["widthMm","depthMm","heightMm","triangles","slots","widthPx","heightPx"];
    static readonly JsonSerializerOptions Json=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true};

    static async Task EditAsync(Window owner,StudioShell model,CheckEntry? old,bool copy=false)
    {
        var desk=model.Desk;
        var id=new TextBox {Text=old!=null && !copy?old.Id:"",IsReadOnly=old!=null && !copy,MaxLength=52,
            PlaceholderText=Say("标识，如 local.furniture","ID, e.g. local.furniture")};
        var body=Stack(Text(Say("只选择需要核对的字段。上下限均包含边界。缺值不会当作零。",
            "Choose fields to inspect. Limits are inclusive. Missing values stay unknown."),true),id);
        var rules=new List<Func<PresetThreshold?>>();
        var header=Line(Text(Say("检查项及单位","Field and unit")),Text(Say("下限","Minimum")),
            Text(Say("上限","Maximum")),Text(Say("必填","Required")));
        for(int i=0;i<4;i++)header.Children[i].Width=i==0?202:103;
        body.Children.Add(header);
        foreach(string field in Fields)
        {
            var row=old?.Info?.Rules.SingleOrDefault(r=>r.Field==field);
            var picked=new CheckBox {Content=Workspace.Measurement(field),IsChecked=row!=null,Width=202};
            var low=new TextBox {Width=103,MaxLength=10,Text=(row?.Low??0).ToString()};
            var high=new TextBox {Name="Max"+field,Width=103,MaxLength=10,Text=row?.High.ToString()??""};
            var required=new CheckBox {IsChecked=row?.Required??true};
            void Sync()=>low.IsEnabled=high.IsEnabled=required.IsEnabled=picked.IsChecked==true;
            picked.IsCheckedChanged+=(_,_)=>Sync();
            Sync();
            rules.Add(()=>
            {
                if(picked.IsChecked!=true)return null;
                if(!uint.TryParse(low.Text,out uint min) || !uint.TryParse(high.Text,out uint max) ||
                    max>int.MaxValue || min>max)throw new FormatException();
                return new(field,PresetFile.Unit(field),min,max,required.IsChecked==true);
            });
            body.Children.Add(Line(picked,low,high,required));
        }
        var error=Text("");
        body.Children.Add(error);
        body.Spacing=7;
        PresetThreshold[] final=[];
        bool Valid()
        {
            try
            {
                final=rules.Select(f=>f()).OfType<PresetThreshold>().ToArray();
                if(final.Length==0 || id.Text is not {Length:>=3} key || !char.IsAsciiLetterLower(key[0]) ||
                   key.EndsWith('.') || key.Contains("..") ||
                   key.Any(c=>!char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c is not ('.' or '-')))throw new FormatException();
                return true;
            }
            catch(FormatException)
            {
                error.Text=Say("请填写小写英文标识、至少一个检查项和有效的非负整数范围。",
                    "Enter a lower-case ID and a non-negative integer range for at least one field.");
                return false;
            }
        }
        if(!await ShowAsync(owner,Say("编辑检查预设","Edit preset"),body,Say("核对内容","Review"),660,597,Valid))return;
        bool editing=old!=null && !copy;
        string text=JsonSerializer.Serialize(new PresetFile(1,id.Text!,editing?old!.Info!.Publisher:"local",
            editing?checked(old!.Version+1):1,final),Json);
        var preview=(await desk.PreviewDocumentAsync(text)).Info;
        var notice=Stack(Text($"{preview.Id}   v{preview.Version}"),
            Text(Say("保存后请在检查预设中启用。替换已有版本会取消其默认状态。",
                "Enable after saving. Replacing a preset clears its previous default."),true));
        foreach(var r in preview.Rules)
            notice.Children.Add(Text($"{Workspace.Measurement(r.Field)}   {r.Low} – {r.High}"+
                (r.Required?Say("   必填","   Required"):"")));
        if(await ShowAsync(owner,Say("核对预设","Review preset"),notice,Say("保存到本库","Save to library"),580,437))
            await desk.AddDocumentAsync(preview,editing?old!.Generation:"0",text);
    }

    internal static async Task ManageAsync(Window owner,StudioShell model)
    {
        var list=await model.Desk.ValidatorsAsync();
        var choices=new ComboBox {SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{Say("新建预设","Create preset")}.Concat(list.Select(EntryName)).ToArray()};
        var action=new ComboBox {SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{Say("编辑","Edit"),Say("复制为新预设","Duplicate"),Say("切换默认预设","Toggle default")}};
        choices.SelectionChanged+=(_,_)=>action.IsVisible=choices.SelectedIndex>0;
        action.IsVisible=false;
        if(!await ShowAsync(owner,Say("自定义检查","Custom checks"),Stack(choices,action,
            Text(Say("先启用预设再设为默认。只在主动检查或工程预查时使用。",
                "Enable before setting a default. Used in requested checks and project reviews."),true)),
            Say("继续","Continue"),550,323))return;
        if(choices.SelectedIndex<=0){await EditAsync(owner,model,null);return;}
        var old=list[choices.SelectedIndex-1];
        if(action.SelectedIndex!=2){await EditAsync(owner,model,old,action.SelectedIndex==1);return;}
        if(!old.Enabled){model.Inform(Say("请先启用该预设。","Enable this preset first."));return;}
        await model.Desk.SetExtensionAsync(old.Id,old.Generation,old.Default?"unset":"default");
    }

    static string EntryName(CheckEntry row)=>row.Id+"   v"+row.Version+(row.Default?Say("   默认","   Default"):
        row.Enabled?"":Say("   已停用","   Disabled"));

    internal static async Task<string?> BatchAsync(Window owner,StudioShell model,string? client=null)
    {
        var available=(await model.Desk.ValidatorsAsync()).OrderByDescending(x=>x.Default).ThenByDescending(x=>x.Enabled).ToArray();
        if(available.Length==0)
        {
            model.Inform(Say("请先新建或导入一个检查预设。","Create or import a preset first."));
            return null;
        }
        var combo=new ComboBox {ItemsSource=available.Select(EntryName).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var choices=new ComboBox {SelectedIndex=model.AnySelection && available[0].Enabled?0:1,HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{Say("批量核对选区并预览报告","Review selected items and preview report"),
                Say("导出预设 JSON","Export preset JSON")}};
        var title=Say("批量检查与导出","Batch checks and export");
        if(!await ShowAsync(owner,title,Stack(combo,choices,Text(Say("报告含选区内名称、修订与测量值。缺少读数的项目单独列出。",
            "Reports include selected names, revisions and measurements. Missing values stay separate."),true)),
            Say("继续","Continue"),565,322))return null;
        var service=model.Sheets??throw new ReadFailure("not_available");
        var current=available[combo.SelectedIndex];
        AssetReference[] selected=[];
        if(choices.SelectedIndex==0)
        {
            if(!model.AnySelection || !current.Enabled)
            {
                model.Inform(Say("请选择物件和已启用的预设。","Select items and an enabled preset."));
                return null;
            }
            selected=await model.SelectedReferencesAsync();
            var batch=await service.ReviewQualityAsync(current.Id,current.Generation,selected,default);
            var content=Stack(Text(EntryName(current)));
            foreach(var row in batch.Items)
            {
                content.Children.Add(Text($"{row.Name}    ·    {row.Format}    ·    {row.Bytes:N0} B"));
                foreach(var r in row.Results)
                    content.Children.Add(Text($"{Workspace.Measurement(r.Field)}    {r.Value?.ToString()??"—"}    [{r.Low}, {r.High}]    {Workspace.ReadingStatus(r.Status)}",true));
            }
            if(!await ShowAsync(owner,Say("检查结果","Check results"),content,Say("导出报告 JSON","Export report JSON"),623,516))return null;
        }
        var folder=await FolderAsync(owner,Say("选择独立位置","Choose a separate location"));
        if(folder==null)return null;
        var plan=await service.ExportQualityAsync(folder,current.Id,current.Generation,selected,default,client);
        var review=Stack(Text(plan.File),Text(EntryName(current)),Text("SHA-256   "+plan.Digest,true));
        if(client!=null)review.Children.Add(Text(Say("仅批准一次，配对码   ","One export for pairing code   ")+client));
        if(!await ShowAsync(owner,title,review,client==null?Say("导出","Export"):Say("批准一次","Approve once"),611,343))return null;
        if(client==null)
        {
            await service.ApplyAsync(plan.Ticket,default);
            model.Desk.Notify(Say("已核验文件   ","Verified file   ")+plan.File);
        }
        return plan.Ticket;
    }
}
