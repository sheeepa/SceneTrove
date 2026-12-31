using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static class ProductDialogs
{
    static TextBox Input(string key,string? text,string hint,int max=160)=>new()
    {
        Name=key,Text=text??"",MaxLength=max,PlaceholderText=hint,
        TextWrapping=TextWrapping.Wrap,AcceptsReturn=max==4096,MaxHeight=92
    };

    static Grid Pair(string first,Control left,string second,Control right)
    {
        var grid=new Grid {ColumnDefinitions=new ColumnDefinitions("*,*"),ColumnSpacing=14};
        grid.Children.Add(Stack(Text(first,true),left));
        var other=Stack(Text(second,true),right);
        Grid.SetColumn(other,1);grid.Children.Add(other);
        return grid;
    }

    static string Status(ProductMember row)=>string.Join("  ·  ",new[]{
        row.Product??Say("散件","Loose"),row.Tags.Length==0?null:string.Join(" / ",row.Tags),
        row.Exclusions.Length==0?null:Say("排除 ","Exclude ")+string.Join(" / ",row.Exclusions),
        row.Fixed?Say("固定","Fixed"):null,row.DescriptionExcluded?Say("隐藏公共描述","Shared description hidden"):null,
        row.Description}.Where(s=>!string.IsNullOrEmpty(s)));

    public static async Task OpenAsync(Window owner,StudioShell model)
    {
        var service=model.Products??throw new ReadFailure("not_available");
        var selected=await model.SelectedReferencesAsync();
        var current=await service.ReadAsync(selected[0],default);
        var list=await service.ListAsync(default);
        var profile=current.Common;
        var options=new List<(string Key,string Text)>();
        void Add(string key,string zh,string en)=>options.Add((key,Say(zh,en)));
        if(selected.Length==1 && profile!=null)
        {
            Add("share","修改包公共资料","Edit shared fields");
            Add("open","查看这个包的物件","Browse this product");
            Add("merge","把整包合入另一主包","Merge the entire product into another");
            Add("dissolve","解散这个主包","Dissolve this product");
        }
        Add("create","用所选物件新建固定成员包","Create a product from this selection");
        if(selected.Length==1 && !current.Member.Fixed)Add("directory","按当前目录分组建包，包含后续新件","Use the source group, including future items");
        if(list.Length>0)Add("assign","移入已有主包","Assign to an existing product");
        Add("loose","移为散件","Make loose");
        Add("follow","重新跟随目录规则","Follow source membership again");
        Add("exclude","排除一个公共标签","Exclude a shared tag");
        Add("include","取消标签排除","Remove a tag exception");
        Add("hide_description","隐藏公共描述","Hide shared description");
        Add("show_description","允许公共描述","Allow shared description");
        if(current.CanUndo && selected.Length==1)Add("undo","撤回上次主包更改","Undo the previous product edit");

        var action=new ComboBox {Name="ProductAction",ItemsSource=options.Select(i=>i.Text).ToArray(),SelectedIndex=0};
        var title=Text(selected.Length==1?current.Member.Name:Say($"已选 {selected.Length} 件",$"{selected.Length} selected"));
        title.FontWeight=FontWeight.SemiBold;title.FontSize=17;
        var name=Input("ProductTitle",profile?.Product,Say("主包名称","Product name"));
        var tags=Input("ProductTags",string.Join(", ",profile?.Tags??[]),Say("多个标签用逗号分隔","Comma-separated tags"),4096);
        var description=Input("ProductDescription",profile?.Description,Say("描述","Description"),4096);
        var maker=Input("ProductAuthor",profile?.Author,Say("作者","Author"));
        var vendor=Input("ProductVendor",profile?.Vendor,Say("供应商","Vendor"));
        var url=Input("ProductSource",profile?.Source,"https://",1024);
        var acquired=Input("ProductAcquired",profile?.Acquired,"YYYY-MM-DD",10);
        var license=Input("ProductLicense",profile?.License,Say("许可说明","License information"),512);
        var evidence=Input("ProductEvidence",profile?.Evidence,Say("来源依据","Evidence"),1024);
        var notes=Input("ProductNotes",profile?.Notes,Say("包备注","Product notes"),4096);
        var fields=Stack(Pair(Say("产品","Product"),name,Say("公共标签","Shared tags"),tags),
            description,new Expander {Header=Say("来源、许可与备注","Source, license and notes"),
                Content=Stack(Pair(Say("作者","Author"),maker,Say("供应商","Vendor"),vendor),
                    Pair(Say("来源网址","Source URL"),url,Say("获取日期","Acquired"),acquired),
                    license,evidence,notes)});
        var target=new ComboBox {Name="ProductTarget",PlaceholderText=Say("选择目标主包","Select the destination"),
            ItemsSource=list.Select(p=>p.Name+"   ·   "+p.Count+"   ·   "+p.Representative.AssetId[..8]).ToArray()};
        var tag=Input("ProductException",null,Say("标签全名","Exact tag name"),256);
        string Command()=>options[action.SelectedIndex].Key;
        bool? editingShared=null;
        void Refresh()
        {
            if(action.SelectedIndex<0)return;
            var key=Command();
            fields.IsVisible=key is "share" or "create" or "directory";
            if(fields.IsVisible && editingShared!=(key=="share"))
            {
                editingShared=key=="share";
                var seed=editingShared==true?profile:null;
                name.Text=seed?.Product??"";
                tags.Text=string.Join(", ",seed?.Tags??[]);
                description.Text=seed?.Description??"";
                maker.Text=seed?.Author??"";
                vendor.Text=seed?.Vendor??"";
                url.Text=seed?.Source??"";
                acquired.Text=seed?.Acquired??"";
                license.Text=seed?.License??"";
                evidence.Text=seed?.Evidence??"";
                notes.Text=seed?.Notes??"";
            }
            target.IsVisible=key is "assign" or "merge";
            tag.IsVisible=key is "exclude" or "include";
        }
        action.SelectionChanged+=(_,_)=>Refresh();
        Refresh();
        var body=Stack(title,Text(selected.Length==1?Status(current.Member):
            Say("多个成员的归属和生效标签将在下一步分别列出。","Review membership and effective tags for each item in the next step."),true),action,fields,target,tag,
            Text(Say("只修改本库归属和显示信息。跨来源合包保留各自许可。公共许可说明不能授权复制。原件不会移动。",
                "Membership and shared fields stay in this library. Shared license notes never grant permission to copy. Files stay in place."),true));
        if(!await ShowAsync(owner,Say("主包与公共资料","Product packs"),body,Say("继续","Continue"),725,570,
            ()=>action.SelectedIndex>=0 && (!target.IsVisible || target.SelectedIndex>=0) &&
                (!fields.IsVisible || !string.IsNullOrWhiteSpace(name.Text)) && (!tag.IsVisible || !string.IsNullOrWhiteSpace(tag.Text))))return;
        if(Command()=="open")
        {
            var check=await service.ReadAsync(selected[0],default);
            if(check.Version!=current.Version || !check.Members.ToHashSet().SetEquals(current.Members))
                throw new ReadFailure("stale_snapshot");
            await model.NavigateAsync("all");
            await model.Desk.SearchAsync(new("",[],Ids:check.Members.Select(m=>m.AssetId).ToArray(),ObjectsOnly:true));
            return;
        }
        var common=fields.IsVisible?new CommonFields(name.Text!,
            (tags.Text??"").Split([',','，','\n'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries),
            description.Text,maker.Text,vendor.Text,url.Text,license.Text,evidence.Text,acquired.Text,notes.Text):null;
        var change=new PrimaryEdit(Command(),selected,common,
            target.IsVisible?list[target.SelectedIndex].Representative:null,tag.IsVisible?tag.Text:null);
        var preview=await service.PreviewAsync(change,default);
        if(preview.Version!=current.Version)throw new ReadFailure("stale_snapshot");
        var review=Stack(Text(Say($"影响 {preview.Count} 件 · 展示前 {preview.Differences.Length} 件更改",
            $"{preview.Count} affected · Showing {preview.Differences.Length} changes")));
        void Field(string caption,string? before,string? after)
        {
            if(before!=after)review.Children.Add(Text(caption+"    "+(before??"—")+"   →   "+(after??"—")));
        }
        Field(Say("作者","Author"),preview.Before?.Author,preview.After?.Author);
        Field(Say("供应商","Vendor"),preview.Before?.Vendor,preview.After?.Vendor);
        Field(Say("来源","Source"),preview.Before?.Source,preview.After?.Source);
        Field(Say("许可说明","License"),preview.Before?.License,preview.After?.License);
        Field(Say("凭据","Evidence"),preview.Before?.Evidence,preview.After?.Evidence);
        Field(Say("日期","Acquired"),preview.Before?.Acquired,preview.After?.Acquired);
        Field(Say("备注","Notes"),preview.Before?.Notes,preview.After?.Notes);
        foreach(var diff in preview.Differences)
        {
            review.Children.Add(Text(diff.Before.Name+"    "+diff.Before.Asset.AssetId[..8]));
            review.Children.Add(Text(Status(diff.Before),true));
            review.Children.Add(Text("→  "+Status(diff.After)));
        }
        if(!await ShowAsync(owner,Say("核对主包变更","Review product changes"),review,
            Say("确认更改","Apply changes"),690,500))return;
        await service.ApplyAsync(preview.Ticket,default);
        await model.Desk.PollAsync();
        if(model.Gallery.CurrentCollection is {} collection)
            await model.Gallery.ShowCollectionAsync(model.Organization!,collection,model.Gallery.Segment,false);
        model.Desk.Notify(Say("主包资料已更新，原件未变。","Product updated. Files remain unchanged."));
    }
}
