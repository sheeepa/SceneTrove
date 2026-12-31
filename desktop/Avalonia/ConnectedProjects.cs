using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Avalonia.Platform.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static partial class ProjectDialogs
{
    internal static async Task<string?> SendAsync(Window owner,StudioShell model,IHostExchange exchange,
        AssetReference[] selected,string? client,string? approvedFolder=null)
    {
        if(exchange is not IHostSessions sessions)throw new ReadFailure("not_available");
        var folder=approvedFolder??await FolderAsync(owner,Say("选择与宿主约定的交换目录","Choose the exchange folder agreed with the host"));
        if(folder==null)return null;
        var active=await sessions.DiscoverAsync(folder,default);
        if(active.Length==0)
        {
            await ShowAsync(owner,Say("没有兼容的在线工程","No compatible project connected"),Stack(Text(Say(
                "在专用工程中用 SceneTrove.Connect 或 Blender 的「连接拾景」选择同一个独立目录。请核对程序版本和本次连接码。",
                "Use SceneTrove.Connect in the dedicated UE project or Connect to SceneTrove in Blender. Select the same private folder and check the version and code."))));
            return null;
        }
        static string Label(HostSession host)=>$"{(host.Host=="ue"?"UE":"Blender")} {host.Version}    {host.Name}    ·    {host.Session[..8]}";
        var list=new ComboBox{Name="ConnectedHost",ItemsSource=active.Select(h=>Label(h.Endpoint)).ToArray(),
            SelectedIndex=Array.FindIndex(active,t=>t.Preferred),HorizontalAlignment=HorizontalAlignment.Stretch,
            PlaceholderText=Say("明确选择工程","Select the destination project")};
        var verified=new CheckBox {Name="VerifiedConnection",Content=Text(Say("我已在对应工程核对连接码和交换目录。",
            "I matched the project code and exchange folder in the host."))};
        var whole=new CheckBox {Content=Text(Say("UE 原生包 · 包含选中项目的整个来源分组",
            "UE packages · Include the complete source group of each selection"))};
        void Reset()
        {
            var index=list.SelectedIndex;
            verified.IsChecked=whole.IsChecked=false;
            whole.IsVisible=index>=0 && active[index].Endpoint.Preset=="ue-static-v2";
        }
        list.SelectionChanged+=(_,_)=>Reset();
        Reset();
        var heading=Say("选择已连接的工程","Choose a connected project");
        if(!await ShowAsync(owner,heading,Stack(Text(folder),list,whole,verified,Text(Say(
            "连接不授予写入权。工程关闭或会话变化时停止，不会改投其他工程。",
            "Connecting grants no write permission. A closed or changed session stops delivery."),true)),
            Say("预查","Review"),710,425,()=>list.SelectedIndex>=0 && verified.IsChecked==true))return null;
        var target=active[list.SelectedIndex];
        var endpoint=target.Endpoint;
        var plan=await sessions.PrepareSendAsync(selected,target.Ticket,client,default,whole.IsVisible && whole.IsChecked==true);
        var body=Stack(Text(Label(endpoint)),Text(whole.IsVisible && whole.IsChecked==true?
            Say("整个来源分组。保留挂载，宿主须核实全部引擎模块。","Entire source group. The host checks mounts and required modules."):
            Say("仅所选项目和已核准的依赖。","Selection and approved dependencies only.")),Text(endpoint.Preset+"    ·    "+plan.Bytes.ToString("N0")+" B"),
            Text(plan.Target,true),new ListBox{MaxHeight=220,ItemsSource=plan.Files},
            Text(Say("只向本次会话发送核对过的副本。请在五分钟内到宿主确认。断开后核实原操作，勿重复发送。",
                "Send only the reviewed copies. Confirm in the host within five minutes. Reconcile the operation if disconnected."),true));
        if(!await ShowAsync(owner,Say("核实接收工程和文件","Verify the target and files"),body,
            client==null?Say("发送副本","Send copies"):Say("只委托这次发送","Approve one send"),690,495))
        {
            sessions.Forget(target.Ticket);
            return null;
        }
        if(client!=null)return plan.Ticket;
        var outcome=await exchange.ConfirmAsync(plan.Ticket,default);
        if(outcome.State!="awaiting_host" || outcome.Simulated)throw new ReadFailure("operation_mismatch");
        await ShowPendingAsync(owner,exchange,plan,endpoint);
        return plan.Ticket;
    }

    static async Task ShowPendingAsync(Window owner,IHostExchange exchange,HostOffer plan,HostSession host)
    {
        var status=Text(Say("文件已经送达。请在目标工程确认导入并核对保存结果。",
            "The files are ready. Review the import and saved results in the destination project."));
        var panel=Stack(Text(host.Name+"    ·    "+host.Session[..8]),Text(plan.Target,true),status);
        if(host.Host=="ue")
        {
            var handle=new Border{Name="HostManifestDrag",Padding=new Avalonia.Thickness(14),
                Background=owner.Background,BorderBrush=Avalonia.Media.Brushes.DarkGoldenrod,
                BorderThickness=new Avalonia.Thickness(1),CornerRadius=new Avalonia.CornerRadius(5),
                Cursor=new Cursor(StandardCursorType.Hand),
                Child=Text(Say("将此清单拖到 UE 内容浏览器","Drag this manifest to the UE Content Browser"))};
            bool sending=false;
            (Avalonia.Point Point,PointerPressedEventArgs Event)? press=null;
            handle.PointerPressed+=(_,e)=>
            {
                if(!sending && e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed)
                {
                    press=(e.GetPosition(handle),e);
                    e.Pointer.Capture(handle);
                    e.Handled=true;
                }
            };
            handle.PointerReleased+=(_,e)=>{press=null;e.Pointer.Capture(null);};
            handle.PointerCaptureLost+=(_,_)=>press=null;
            handle.PointerMoved+=async (_,e)=>
            {
                if(sending || press is not {} start || !e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed ||
                    ((Avalonia.Vector)(e.GetPosition(handle)-start.Point)).Length<6)return;
                sending=true;
                press=null;
                e.Pointer.Capture(null);
                try
                {
                    // A replay verifies the original output and session. It cannot select a different target.
                    var state=await exchange.ConfirmAsync(plan.Ticket,default);
                    if(state.State!="awaiting_host" || state.Simulated || !handle.IsAttachedToVisualTree())
                        throw new ReadFailure("host_disconnected");
                    string manifest=Path.Combine(plan.Target,"SceneTroveArchive.json");
                    using var item=await owner.StorageProvider.TryGetFileFromPathAsync(manifest)??throw new ReadFailure("archive_changed");
                    using var data=new DataTransfer();
                    data.Add(DataTransferItem.CreateFile(item));
                    await DragDrop.DoDragDropAsync(start.Event,data,DragDropEffects.Copy);
                }
                catch(Exception)
                {
                    status.Text=Say("无法确认目标或清单。请在宿主检查原操作。","Check the original operation and session in the host.");
                }
                finally {sending=false;}
            };
            panel.Children.Add(handle);
        }
        panel.Children.Add(Text(host.Host=="ue"?Say("也可用 SceneTrove.Receive 选择此目录内的 SceneTroveArchive.json。",
            "Alternatively select SceneTroveArchive.json in this folder using SceneTrove.Receive."):
            Say("在 Blender 的「文件 → 导入 → 拾景」选择此目录内的 SceneTroveArchive.json。",
                "In Blender choose File → Import → SceneTrove and select this folder's SceneTroveArchive.json."),true));
        await ShowAsync(owner,Say("等待宿主确认","Awaiting host confirmation"),panel,width:690,height:426);
    }
}
