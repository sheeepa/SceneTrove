using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class ComponentPanel : UserControl
{
    readonly Workspace model;
    CancellationTokenSource? stop;
    public bool Busy=>stop!=null;
    public bool LastSucceeded{get;private set;}
    public ComponentPanel(Workspace model)
    {
        this.model=model;
        InitializeComponent();
        Refresh();
        Loaded+=WaitForLibrary;
    }
    async void WaitForLibrary(object sender,RoutedEventArgs e)
    {
        if(!model.CanSearch || Busy)return;
        Modules.IsEnabled=false;
        try
        {
            while(IsLoaded && model.Online && !Busy && (await model.ModelStatus()).Running)
            {
                Message.Text=TextOf("正在恢复索引或建库，完成后可以管理组件。");
                await Task.Delay(600);
            }
            if(!Busy)Message.Text="";
        }
        catch(Exception){Message.Text=TextOf("无法读取建库状态，请关闭面板后重试。");}
        finally{if(!Busy)Modules.IsEnabled=true;}
    }
    ComponentUpdate? proposed;
    bool paused,clearing;
    sealed record Item(LocalPack Data,PackFile? Local,DownloadPlan? Transfer)
    {
        public Visibility Available=>Local!=null && Data.Status is PackStatus.Missing or PackStatus.Damaged?
            Visibility.Visible:Visibility.Collapsed;
        public Visibility Online=>Transfer is {Hosts.Length:>0} && Data.Status is PackStatus.Missing or PackStatus.Damaged?
            Visibility.Visible:Visibility.Collapsed;
        public Visibility Cached=>Transfer is {Stored:>0}?Visibility.Visible:Visibility.Collapsed;
        public Visibility CanReuse=>Transfer!=null && Data.Status is PackStatus.Missing or PackStatus.Damaged?
            Visibility.Visible:Visibility.Collapsed;
        public string Title=>Data.Role switch
        {
            "Search"=>TextOf("智能检索    EmbeddingGemma 2"),
            "Caption"=>TextOf("图片描述    Qwen3-VL 2B"),
            _=>TextOf("独显建库加速")
        };
        public string Description=>Data.Role switch
        {
            "Search"=>TextOf("本地运行环境与图文双索引。日常查询只使用 CPU。"),
            "Caption"=>TextOf("离线识别主体、材料与结构，按需补充描述。需要智能检索。"),
            _=>TextOf("可选。仅在编辑器空闲时用于建库和识图，需要兼容的显卡及驱动。")
        };
        public string Size=>$"{Data.Archive}    ·    {Data.Bytes/1073741824d:0.00} GiB";
        public string State=>Data.Status switch
        {
            PackStatus.Registered=>Data.DependenciesReady?TextOf("已登记"):TextOf("依赖未启用"),
            PackStatus.Disabled=>TextOf("已停用"),PackStatus.Damaged=>TextOf("需修复"),
            _=>Data.DependenciesReady?TextOf("未安装"):TextOf("先装智能检索")
        };
        public bool CanInstall=>Data.DependenciesReady;
        public bool CanSwitch=>CanInstall || Data.Status==PackStatus.Registered;
        public string Action=>Data.Status==PackStatus.Missing?TextOf("选择组件包…"):TextOf("重新安装…");
        public Visibility Existing=>Data.Status is PackStatus.Registered or PackStatus.Disabled?Visibility.Visible:Visibility.Collapsed;
        public string Switch=>Data.Status==PackStatus.Disabled?TextOf("启用"):TextOf("停用");
    }
    void Refresh()
    {
        Modules.ItemsSource=model.PacksForInstall().Select(x=>new Item(
            model.Intelligence?.Approved(x.Role)==false && x.Status==PackStatus.Registered?
                x with{Status=PackStatus.Disabled}:x,model.Intelligence?.FindLocal(x.Role),model.Intelligence?.Plan(x.Role,"auto"))).ToArray();
        if(model.Storage() is {} space)
            Location.Text=Phrase($"磁盘可用 {space.Free/1073741824d:N1} GiB    ·    {Path.Combine(model.LocalFolder??"","Components")}");
    }
    static Item Target(object button)=>(Item)((Button)button).DataContext;
    void OverFile(object sender,DragEventArgs e)=>PackDrop.Over(e,!Busy && proposed==null && Modules.IsEnabled);
    void PickDropped(object sender,DragEventArgs e)
    {
        e.Handled=true;
        if(!Busy && proposed==null && Modules.IsEnabled && PackDrop.FileName(e.Data) is string path)Offer(path,null);
    }
    void DownloadPack(object sender,RoutedEventArgs e)=>Propose(new(Target(sender).Data.Role,PackAction.Install));
    void ClearPack(object sender,RoutedEventArgs e)=>Propose(new(Target(sender).Data.Role,PackAction.Verify),true);
    void ReusePack(object sender,RoutedEventArgs e)
    {
        var role=Target(sender).Data.Role;
        var dialog=new OpenFolderDialog{Title=TextOf("选择旧版 LibraryData 目录"),Multiselect=false,AddToRecent=false};
        if(dialog.ShowDialog(Window.GetWindow(this))!=true)return;
        try
        {
            var previous=model.Intelligence!.Previous(role,dialog.FolderName);
            Propose(new(role,PackAction.Copy,previous.Path));
        }
        catch(Exception){Message.Text=TextOf("旧库中没有可复用的同版组件。请改用独立组件包。");}
    }
    void UseLocal(object sender,RoutedEventArgs e)
    {
        var item=Target(sender);
        if(item.Local!=null)Offer(item.Local.Path,item.Data.Role);
    }
    public void Offer(string path,string? role)
    {
        try
        {
            if(model.Intelligence==null)return;
            var file=model.Intelligence.Identify(path);
            if(role!=null && role!=file.Role)throw new InvalidDataException();
            Propose(new(file.Role,PackAction.Install,path));
        }
        catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            Message.Text=TextOf("组件包不匹配或内容已损坏。请重新核对组件名称和版本。");
        }
    }
    void Propose(ComponentUpdate edit,bool clear=false)
    {
        if(Busy || proposed!=null || !Modules.IsEnabled)return;
        var item=Modules.Items.Cast<Item>().Single(p=>p.Data.Role==edit.Role);
        if(!clear && !item.CanInstall){Message.Text=TextOf("先装智能检索");return;}
        clearing=clear;
        bool online=!clear && edit.Action==PackAction.Install && edit.Source==null;
        Network.Configure(model.Intelligence,edit.Role,online);
        if(online && Network.Plan==null){Message.Text=TextOf("未配置可用的下载来源。");return;}
        proposed=edit;
        ConfirmChoice.Content=clear?TextOf("确认清理"):TextOf("同意并启用");
        ActionTitle.Text=item.Title;
        ActionDetails.Text=clear?TextOf("只清理该组件已核验的下载缓存。保留已安装的组件、索引和你的资料。"):
            (online?item.Data.Archive:edit.Source==null?TextOf("核验本机文件后启用"):Path.GetFileName(edit.Source))+
            "  ·  "+$"{item.Data.Bytes/1073741824d:0.00} GiB"+"\n"+item.Description+"\n"+
            TextOf("确认即同意该组件的使用与隐私说明及第三方许可。可按 F1 查看说明，原文见 Notices。");
        ActionDetails.ToolTip=edit.Source;
        Decision.Visibility=Visibility.Visible;
        Modules.Visibility=Visibility.Collapsed;
        Message.Text="";
        ConfirmChoice.Focus();
    }
    void UndoChoice(object sender,RoutedEventArgs e)
    {
        proposed=null;
        Decision.Visibility=Visibility.Collapsed;
        Modules.Visibility=Visibility.Visible;
    }
    async void AcceptChoice(object sender,RoutedEventArgs e)
    {
        if(proposed is not {} edit || Busy)return;
        var plan=Network.Plan;
        if(plan is {EnoughSpace:false}){Message.Text=TextOf("可用空间不足。");return;}
        UndoChoice(sender,e);
        await ApplyAsync(edit,plan,clearing);
    }
    async void Install(object sender,RoutedEventArgs e)
    {
        var m=Target(sender);
        var file=new OpenFileDialog{Title=m.Action,Filter="Shijing (*.sjpack)|*.sjpack",Multiselect=false,AddToRecent=false};
        if(file.ShowDialog(Window.GetWindow(this))==true)
        {
            if(model.Intelligence!=null)Offer(file.FileName,m.Data.Role);
            else await ApplyAsync(new(m.Data.Role,PackAction.Install,file.FileName));
        }
    }
    async void SwitchPack(object sender,RoutedEventArgs e)
    {
        var m=Target(sender).Data;
        var edit=new ComponentUpdate(m.Role,m.Status==PackStatus.Disabled?PackAction.Enable:PackAction.Disable);
        if(model.Intelligence!=null && edit.Action==PackAction.Enable)Propose(edit);
        else await ApplyAsync(edit);
    }
    async void VerifyPack(object sender,RoutedEventArgs e)=>await ApplyAsync(new(Target(sender).Data.Role,PackAction.Verify));
    public async Task ApplyAsync(ComponentUpdate edit,DownloadPlan? download=null,bool clear=false)
    {
        if(Busy)return;
        using var token=new CancellationTokenSource();
        stop=token;
        LastSucceeded=false;
        paused=false;
        Done.IsEnabled=Modules.IsEnabled=false;
        Meter.Value=0;
        Cancel.Visibility=Meter.Visibility=Visibility.Visible;
        Message.Text=TextOf("正在核对文件…");
        var progress=new Progress<ComponentProgress>(p=>{
            if(stop!=token)return;
            Meter.Value=100d*p.Done/Math.Max(1,p.Total);
            var phase=PackDrop.Phase(p.Phase);
            Message.Text=$"{phase}    {Meter.Value:0}%";
        });
        try
        {
            if(clear)
            {
                var bytes=await model.Intelligence!.ClearCacheAsync(edit.Role,token.Token);
                Message.Text=Phrase($"已清理 {bytes/1e9:N2} GB 下载缓存。");
                LastSucceeded=true;
                return;
            }
            if(download!=null)
            {
                PauseDownload.Visibility=Visibility.Visible;
                var transfer=new Progress<TransferProgress>(p=>{
                    if(stop!=token || PauseDownload.Visibility!=Visibility.Visible)return;
                    Message.Text=DownloadChoice.Describe(p);
                    Meter.Value=100d*p.Done/Math.Max(1,p.Total);
                });
                var file=await model.Intelligence!.AcquireAsync(download,transfer,token.Token);
                PauseDownload.Visibility=Visibility.Collapsed;
                edit=edit with{Source=file.Path};
            }
            await model.ApplyPackAsync(edit,progress,token.Token);
            LastSucceeded=true;
            Message.Text=edit.Action switch {
                PackAction.Verify=>TextOf("校验通过，组件文件完整。"),
                PackAction.Disable when model.Intelligence!=null=>TextOf("已停用，原文件与资料保留。"),
                _ when model.Intelligence!=null=>TextOf("组件已核验，已刷新本机连接。"),
                PackAction.Disable=>TextOf("已登记停用。重开后生效，原文件保留。"),
                _=>TextOf("已核验并登记。请关闭全部拾景窗口并重新打开，再建立索引。")};
        }
        catch(OperationCanceledException){Message.Text=paused?TextOf("已暂停。确认后从已核验的部分继续。"):
            TextOf("操作已取消。已核验的下载可以继续使用。");}
        catch(Exception) when(PauseDownload.Visibility==Visibility.Visible)
        {Message.Text=TextOf("下载未完成。可重试、切换来源或从本机安装。");}
        catch(InvalidDataException){Message.Text=TextOf("组件包不匹配或内容已损坏。请重新核对组件名称和版本。");}
        catch(CoreError error){Message.Text=error.Message;}
        catch(Exception){Message.Text=TextOf("操作未完成。请检查磁盘空间、目录权限与组件占用，原登记保持不变。");}
        finally
        {
            stop=null;
            Done.IsEnabled=Modules.IsEnabled=true;
            Cancel.Visibility=Meter.Visibility=PauseDownload.Visibility=Visibility.Collapsed;
            if(model.CanManagePacks)Refresh();
            else Modules.IsEnabled=false;
        }
    }
    void HoldDownload(object sender,RoutedEventArgs e){paused=true;stop?.Cancel();}
    public void Stop()=>stop?.Cancel();
    void CancelWork(object sender,RoutedEventArgs e)=>Stop();
    void Finish(object sender,RoutedEventArgs e)=>Window.GetWindow(this)?.Close();
}

public partial class MainWindow
{
    async void ComponentSettings(object sender,RoutedEventArgs e)
    {
        if(Model.Intelligence is {Accepted:false})await OfferIntelligenceAsync();
        else ShowComponents();
    }
    void ShowComponents()
    {
        if(!Model.CanManagePacks)return;
        if(Model.Intelligence!=null && Application.Current.Windows.OfType<MainWindow>().Count()>1)
        {
            Model.Notify(TextOf("请先完成当前任务并关闭其他拾景窗口，再启用智能搜索。"));
            return;
        }
        var pane=new ComponentPanel(Model);
        var window=Sheet(TextOf("拾景 · 智能搜索组件"),660,812,pane);
        window.Closing+=(_,e)=>{if(pane.Busy){e.Cancel=true;pane.Stop();}};
    }
}
