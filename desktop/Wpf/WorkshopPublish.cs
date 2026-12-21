using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;
public partial class WorkshopWindow
{
    async void PlanClick(object sender,RoutedEventArgs e)=>await Run(Plan);
    async Task Plan()
    {
        if(inputs.Count==0){Message.Text=TextOf("请先添加输入。");return;}
        if(applyTexture!=null && !applyTexture())return;
        InvalidatePreview();
        var n=generation;
        var request=new CopyRequest(Scope(),BatchLabel.Text,CopyItems.IsChecked==true,masks,normal);
        Message.Text=TextOf("正在内存中生成预览和核对依赖…");
        var plan=await model.PlanCopiesAsync(request);
        if(!IsLoaded||n!=generation)return;
        Present(plan,null);
    }
    string Target(string name)=>Path.Combine(model.LocalFolder??"","WorkshopCopies",name);
    void Present(CopyPreview plan,CopyRun? prior)
    {
        StartPage(PreviewTab,TextOf("变更预览"),TextOf("只在资料库的副本工作区新建目录。不会覆盖已有目录、改动原件或写入 UE。"));
        preview=plan;recovering=prior;
        Message.Text=Summary(plan.Audit);
        var summary=Section(DetailArea);
        summary.Children.Add(Label(Target(plan.Label),14,"Accent"));
        summary.Children.Add(Label(TextOf("新增文件")+"  "+(plan.Files.Length-(prior?.Done??0))+"   ·   "+
            TextOf("可复用")+"  "+(prior?.Done??0)+"   ·   "+TextOf("仅建议")+"  "+plan.Skipped.Length+"   ·   "+Workspace.SizeText(plan.Bytes),14));
        foreach(int i in plan.Skipped)
            summary.Children.Add(Label(plan.Audit.Items[i].Asset.Name+"   ·   "+TextOf("未列入写入清单"),12,"Subtle"));
        if(plan.Ticket==null)
        {
            summary.Children.Add(Label(WorkshopText.Note(plan.Reason),15,"Warning"));
            Message.Text=TextOf("计划未就绪，没有写入任何文件。");
        }
        if(plan.Before.Length>0 && plan.After.Length>0)
        {
            var pair=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new Thickness(0,4,0,6)};
            foreach(var (label,bytes) in new[]{(TextOf("输入示例"),plan.Before),(TextOf("输出预览"),plan.After)})
            {
                var column=Section(pair);
                column.Children.Add(Label(label,12,"Subtle"));
                column.Children.Add(new Image{Source=PreviewCache.Decode(Convert.FromHexString(bytes),350),Stretch=Stretch.Uniform,Height=146});
            }
            DetailArea.Children.Add(pair);
        }
        if(plan.Ticket!=null)
        {
            var footer=new WrapPanel{Name="Confirmation"};
            var consent=new CheckBox{Name="AllowOutput",Content=new TextBlock{Text=TextOf("我有权处理所选素材，已核对映射、提示和新目录"),TextWrapping=TextWrapping.Wrap},Margin=new Thickness(5,11,12,5)};
            var accept=ButtonFor("WriteCopies",prior==null?TextOf("确认生成副本"):TextOf("确认继续此批次"),async()=>{
                if(consent.IsChecked==true && preview==plan && recovering==prior)await Write(plan,prior);
            },true);
            accept.IsEnabled=false;
            consent.Click+=(_,_)=>accept.IsEnabled=consent.IsChecked==true;
            footer.Children.Add(consent);footer.Children.Add(accept);DetailArea.Children.Add(footer);
        }
        int k=0;
        foreach(var file in plan.Files)
        {
            var row=Section(DetailArea);
            row.Children.Add(Label((++k)+".  "+file.Name+"    ·    "+Workspace.SizeText(file.Bytes),15));
            row.Children.Add(Label(file.Before,12,"Subtle"));
            if(file.Note!="" && file.Note!="copy")row.Children.Add(Label(file.Note=="relinked"?TextOf("已在内存中复读新引用"):file.Note,13,"Ready"));
            if(file.Needs.Length>0)row.Children.Add(Label(TextOf("前置文件")+"    "+string.Join("  ·  ",file.Needs),12,"Subtle"));
            row.ToolTip="SHA-256   "+file.Sha256;
        }
    }
    async Task Write(CopyPreview plan,CopyRun? prior)
    {
        preview=null;recovering=null;
        Stop.Visibility=Visibility.Visible;
        var run=await model.PublishCopiesAsync(plan,prior,true,()=>stop||!IsLoaded,
            progress=>Message.Text=WorkshopText.Phase(progress.Phase)+"   ·   "+progress.Done+" / "+progress.Total);
        if(!IsLoaded)return;
        await ShowHistory();
        Message.Text=WorkshopText.Phase(run.Phase)+"   ·   "+run.Label;
    }
    async void HistoryClick(object sender,RoutedEventArgs e)=>await Run(ShowHistory);
    async Task ShowHistory()
    {
        InvalidatePreview();
        StartPage(HistoryTab,TextOf("记录与恢复"),TextOf("先核对现场。撤回将本批移至保留区；外部改动、来源占用或已有目标会阻止移动。"));
        var history=await model.ProductionHistoryAsync();
        if(history.Length==0)DetailArea.Children.Add(Label(TextOf("还没有生成记录。先选择资产，再预览变更。"),14,"Subtle"));
        foreach(var record in history)
        {
            var box=Section(DetailArea);
            var phase=WorkshopText.Phase(record.Phase);
            box.Children.Add(Label(record.Label+"    ·    "+phase+"   "+record.Done+" / "+record.Total,16,record.Phase=="complete"?"Ready":"Ink"));
            var path=Target(record.Label);
            var date=DateTimeOffset.FromUnixTimeSeconds(long.Parse(record.Touched,System.Globalization.CultureInfo.InvariantCulture)).ToLocalTime().ToString("g");
            box.Children.Add(Label(date+"   ·   "+record.Id[..Math.Min(8,record.Id.Length)],12,"Subtle"));
            if(record.Phase=="complete")box.Children.Add(new TextBox{Text=path,IsReadOnly=true,TextWrapping=TextWrapping.Wrap});
            var controls=new WrapPanel();
            box.Children.Add(controls);
            var info=new StackPanel();box.Children.Add(info);
            controls.Children.Add(ButtonFor("CheckCopies",TextOf("核对现场"),async()=>{
                var checkedRun=await model.MoveBatchAsync(record,"check");
                await ShowHistory();
                Message.Text=checkedRun.Label+"   ·   "+WorkshopText.Phase(checkedRun.Phase);
            }));
            controls.Children.Add(ButtonFor("DetailsOfRun",TextOf("处理回执"),async()=>{
                var receipt=await model.ReceiptAsync(record);info.Children.Clear();
                info.Children.Add(Label("SHA-256   "+receipt.Run.Proof,12,"Subtle"));
                if(!receipt.VerifiedScope)info.Children.Add(Label(TextOf("旧范围不再有效，已隐藏原件与清单。"),13,"Warning"));
                foreach(var f in receipt.Files)
                    info.Children.Add(Label(f.Before+"  →  "+f.Name+"   ·   "+Workspace.SizeText(f.Bytes),12));
            }));
            if(record.Phase=="paused")
                controls.Children.Add(ButtonFor("ResumeCopies",TextOf("继续并重新预览"),async()=>{
                    var next=await model.RecoverCopiesAsync(record);
                    Present(next,record);
                }));
            if(record.Phase is "complete" or "held")
            {
                bool withdraw=record.Phase=="complete";
                controls.Children.Add(ButtonFor("ChangeLocation",withdraw?TextOf("撤回此批"):TextOf("恢复此批"),()=>{
                    info.Children.Clear();
                    info.Children.Add(Label(TextOf("请先关闭正在使用副本的软件。只有本批全部文件保持原样才会移动。"),13,"Warning"));
                    info.Children.Add(ButtonFor("ConfirmMove",withdraw?TextOf("确认撤回"):TextOf("确认恢复"),async()=>{
                        await model.MoveBatchAsync(record,withdraw?"park":"restore");
                        await ShowHistory();
                    },true));
                    return Task.CompletedTask;
                }));
            }
        }
    }
}
