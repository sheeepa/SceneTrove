using System.Windows;
using System.Windows.Controls;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;
public partial class ImportHistory : UserControl
{
    readonly Workspace model;
    ImportRecord[] rows=[];
    ImportRecord? current;
    Confirmation? permit;
    ImportIntent? intent;
    Workspace.BatchCheck? observed;
    bool busy;
    public bool Busy=>busy;

    public ImportHistory(Workspace owner)
    {
        model=owner;
        InitializeComponent();
        Loaded+=async (_,_)=>await Work(RefreshAsync);
    }
    async Task Work(Func<Task> action)
    {
        if(busy)return;
        busy=true;
        try{
            IsEnabled=false;
            await action();
        }
        catch(CoreError e){Message.Text=e.Message;Forget();}
        catch(Exception){Message.Text=TextOf("暂时无法确认结果，请保留现场并刷新。");Forget();}
        finally{IsEnabled=true;busy=false;}
    }
    void Forget()
    {
        Approval.Visibility=Visibility.Collapsed;
        Message.Visibility=Visibility.Visible;
        permit=null;
        intent=null;
        Agree.IsChecked=false;
        Withdraw.IsEnabled=Restore.IsEnabled=false;
    }
    async Task RefreshAsync()
    {
        var last=current?.Operation;
        Forget();
        var records=await model.ImportHistoryAsync();
        if(!IsLoaded)return;
        rows=records;
        Runs.ItemsSource=rows.Select(x=>$"{x.TargetId??TextOf("凭据待核对")}   /   {(x.State=="committed"?TextOf("已写入"):Workspace.ImportStatusText(x.State))}   /   {x.Operation[..8]}").ToArray();
        Runs.SelectedIndex=rows.Length==0?-1:Math.Max(0,Array.FindIndex(rows,x=>x.Operation==last));
        if(rows.Length==0)Draw(null,false);
    }
    void Draw(ImportRecord? row,bool checkedNow)
    {
        current=row;
        observed=null;
        Live.Visibility=Visibility.Collapsed;
        SyncUE.IsEnabled=false;
        SyncUE.Content=TextOf("定位确定项");
        ReadUE.Visibility=SyncUE.Visibility=model.CanVerify && row?.State=="committed"?
            Visibility.Visible:Visibility.Collapsed;
        ReadUE.IsEnabled=model.CanVerify && row?.State=="committed" && !checkedNow;
        Forget();
        Inspect.IsEnabled=row!=null;
        Summary.Text=row==null?TextOf("暂无导入记录"):Workspace.ImportStatusText(row.State);
        Restore.Visibility=checkedNow && row?.State is "undoing" or "restoring"?Visibility.Visible:Visibility.Collapsed;
        Cost.Text=row?.Bytes is {} value ? Phrase($"新增 {row.Files:N0} 文件   ·   {ulong.Parse(value):N0} 字节   ·   复用 {row.Reused:N0} 包"):"";
        Receipt.Text=row==null?"":Phrase($"工程  {row.TargetId}   ·   方案版本  {row.Revision}\n操作  {row.Operation}\n")+string.Join("\n",row.Items??[]);
        Withdraw.IsEnabled=checkedNow && row?.State=="committed";
        Restore.IsEnabled=checkedNow && row?.State is "undoing" or "restoring";
        Message.Text=row==null?TextOf("完成一次隔离工程导入后，在这里核对记录。"):
            row.State=="review"?TextOf("凭据或文件无法核实。请保留现场，不要再次提交。"):
            checkedNow?TextOf("已重新核对当前磁盘文件和受保护回执。"):
            row.State=="committed" && !model.CanVerify?TextOf("当前资料位置未配备受限编辑器，无法回读 UE。仍可在关工程后核对文件和申请撤回。"):
            ReadUE.IsEnabled?TextOf("目前显示上次登记状态。受限编辑器已打开时可核对 UE 加载。其余情况请关闭编辑器后核对现场。"):
            TextOf("记录为上次登记状态。请先关闭编辑器，再核对现场。");
    }
    void SelectRun(object sender,SelectionChangedEventArgs e)
    {
        var k=Runs.SelectedIndex;
        Draw(k>=0 && k<rows.Length?rows[k]:null,false);
    }
    async void ReadEditor(object sender,RoutedEventArgs e)=>await Work(async ()=>{
        if(current is not {State:"committed"} row)return;
        Forget();
        observed=null;
        SyncUE.IsEnabled=false;
        Live.Visibility=Visibility.Collapsed;
        Message.Text=TextOf("正在核对受限编辑器、回执和依赖包…");
        var proof=await model.LoadCommittedAsync(row);
        if(!IsLoaded || current!=row)return;
        observed=proof;
        Live.Text=Phrase($"UE {proof.Peer.Pid}  ·  已加载 {proof.Proof.Count} 包  ·  {proof.Proof.Meshes} 网格  ·  {proof.Proof.Slots} 材质槽  ·  {proof.Proof.Blueprints} 蓝图  ·  {proof.Proof.SkeletonLinks} 处骨架引用");
        if(proof.Proof.Blueprints>0)
            Live.Text+=Phrase($"\n{proof.Proof.Components} 个组件  ·  网格模板已绑定 {proof.Proof.BoundMeshes}/{proof.Proof.MeshComponents}  ·  {proof.Proof.GraphTemplates} 个图表组件模板  ·  {proof.Proof.ScriptFunctions} 个脚本函数  ·  编译警告涉及 {proof.Proof.CompileWarnings} 个蓝图。动态绑定待核验 {proof.Proof.DynamicEntries} 件");
        Live.Visibility=Visibility.Visible;
        Summary.Text=TextOf("已写入，已核对 UE 加载");
        SyncUE.IsEnabled=true;
        SyncUE.Content=TextOf("定位确定项");
        Message.Text=TextOf("可在当前 UE 内容浏览器定位确定项。关闭编辑器后请重新核对现场，再申请撤回。");
    });
    async void SyncEditor(object sender,RoutedEventArgs e)=>await Work(async ()=>{
        if(current is not {State:"committed"} row || observed==null)return;
        Message.Text=TextOf("正在等待 UE 返回实际选中对象…");
        try{
            var selected=await model.LocateBatchAsync(row,observed);
            if(!IsLoaded || current!=row)return;
            Summary.Text=TextOf("已写入，已加载并定位");
            Message.Text=Phrase($"UE 内容浏览器已选中 {selected.Length} 个对象\n")+string.Join("\n",selected);
            SyncUE.Content=TextOf("重新定位");
        }catch(Exception){
            Summary.Text=TextOf("已写入，本次定位未确认");
            Message.Text=TextOf("请只重试定位。若编辑器已重启或配对到期，请先重新核对 UE 加载。无需重复导入。");
            SyncUE.Content=TextOf("重试定位");
        }
    });
    async void Reload(object sender,RoutedEventArgs e)=>await Work(RefreshAsync);
    async void Recheck(object sender,RoutedEventArgs e)=>await Work(async ()=>{
        if(current==null)return;
        var row=await model.InspectRunAsync(current.Operation);
        if(row.Operation==current.Operation)Draw(row,true);
    });
    async Task Prepare(string action)
    {
        if(current is not {TargetId:{} id,SceneId:{} scene,Revision:{} revision} row)return;
        intent=new ImportIntent(action,id,scene,revision,row.Seal,row.Operation);
        permit=await model.RequestPermission(intent);
        Withdraw.IsEnabled=Restore.IsEnabled=false;
        Apply.Content=action=="undo"?TextOf("确认撤回"):TextOf("确认补回");
        Prompt.Text=Phrase($"隔离工程 {id}   ·   操作 {row.Operation}\n")+(action=="undo"?
            Phrase($"仅移走本批新增的 {row.Files} 个文件。复用和其他文件不会被移动。"):
            TextOf("仅放回已移走且未经修改的原副本。遇到同名内容立即停止。"));
        Message.Visibility=Visibility.Collapsed;
        Approval.Visibility=Visibility.Visible;
        Approval.BringIntoView();
    }
    void Agreed(object sender,RoutedEventArgs e)=>Apply.IsEnabled=permit!=null && Agree.IsChecked==true;
    async void RequestUndo(object sender,RoutedEventArgs e)=>await Work(()=>Prepare("undo"));
    async void RequestRepair(object sender,RoutedEventArgs e)=>await Work(()=>Prepare("repair"));
    async void CancelConfirmation(object sender,RoutedEventArgs e)=>await Work(async ()=>{
        var ticket=permit;
        Forget();
        if(ticket!=null)await model.CancelPermission(ticket);
        Message.Text=TextOf("已取消，未改动文件。");
    });
    async void Confirm(object sender,RoutedEventArgs e)=>await Work(async ()=>{
        if(permit==null || intent==null || intent.Original!=current?.Operation || Agree.IsChecked!=true)return;
        var action=intent;var ticket=permit;
        Forget();
        var result=await model.ConfirmAsync(action,ticket,p=>Message.Text=$"{Workspace.ImportStatusText(p.Phase)}  {p.Done} / {p.Total}");
        await RefreshAsync();
        Draw(await model.InspectRunAsync(result.Operation),true);
    });
}

public partial class MainWindow
{
    void HistoryClicked(object sender,RoutedEventArgs e)
    {
        if(!Model.CanImport)return;
        var history=new ImportHistory(Model);
        var dialog=Sheet(TextOf("拾景 · 导入历史"),625,660,history);
        dialog.Closing+=(_,args)=>{if(history.Busy && Model.Online)args.Cancel=true;};
    }
}
