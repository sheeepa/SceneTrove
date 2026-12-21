using System.IO;
using System.Windows;
using System.Windows.Controls;
using Shijing.Presentation;
using Shijing.Contracts;

namespace Shijing.Wpf;

public partial class SmartWelcome:Window
{
    readonly SmartEdition edition;
    readonly bool room;
    PackFile? selected;
    bool pause;
    bool Reusable=>edition.Search.Status is Shijing.Contracts.PackStatus.Registered or Shijing.Contracts.PackStatus.Disabled;
    CancellationTokenSource? work;
    public bool EnabledHere {get;private set;}
    public bool Installing=>work!=null;

    public SmartWelcome(SmartEdition service,long free)
    {
        edition=service;
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        room=free>=service.RequiredBytes+512L*1024*1024;
        Space.Text=Phrase($"当前盘可用 {free/1073741824d:N1} GiB。还需解包 {service.RequiredBytes/1073741824d:N2} GiB，建库另留 80 GiB。");
        selected=Reusable?null:edition.FindLocal("Search");
        Network.Changed+=()=>{Agreement.IsChecked=false;Describe();};
        Network.Configure(edition,"Search",selected==null && !Reusable);
        Height=Math.Min(SystemParameters.WorkArea.Height,Network.Plan==null?720:810);
        Reuse.Visibility=Reusable?Visibility.Collapsed:Visibility.Visible;
        Describe();
        if(!room)Info.Text=TextOf("组件空间不足。请先使用名称搜索，腾出空间后再启用。");
        else if(free<service.RequiredBytes+80L*1024*1024*1024)
            Info.Text=TextOf("组件可以安装，但建库需要更多可用空间。");
        if(edition.PreferenceError)Info.Text=TextOf("无法核实本机授权记录。请检查用户资料位置，未启动智能服务。");
        SizeChanged+=(_,_)=>AgreementLabel.MaxWidth=Math.Max(185,ActualWidth-130);
        Closing+=(_,e)=>{if(Installing){e.Cancel=true;work!.Cancel();}};
    }

    void Describe()
    {
        Origin.Text=selected?.Installed==true?TextOf("已选择旧资料库。确认后仅核验并复制智能检索组件，不修改旧库。"):
            selected!=null?Phrase($"本机文件    {Path.GetFileName(selected.Path)}    ·    {selected.Bytes/1e9:N2} GB"):
            Reusable?TextOf("本机已有智能检索，确认后将核验并复用。"):
            Network.Plan!=null?TextOf("确认后下载并核验智能检索。资产与搜索词留在本机。"):
            TextOf("请从本机选择或拖入 Shijing-Search-2.sjpack。也可以先按名称搜索。");
        Origin.ToolTip=selected?.Path;
    }
    void ReuseSearch(object sender,RoutedEventArgs e)
    {
        if(Installing)return;
        var picker=new Microsoft.Win32.OpenFolderDialog{Title=TextOf("选择旧版 LibraryData 目录"),Multiselect=false,AddToRecent=false};
        if(picker.ShowDialog(this)==true)SelectArchive(picker.FolderName,true);
    }
    void PickArchive(object sender,RoutedEventArgs e)
    {
        if(Installing)return;
        var file=new Microsoft.Win32.OpenFileDialog{Title=TextOf("选择智能检索离线包"),
            Filter="Shijing (*.sjpack)|*.sjpack",Multiselect=false,AddToRecent=false};
        if(file.ShowDialog(this)==true)SelectArchive(file.FileName);
    }
    void OverFile(object sender,DragEventArgs e)=>PackDrop.Over(e,!Installing);
    void PickDropped(object sender,DragEventArgs e)
    {
        e.Handled=true;
        if(!Installing && PackDrop.FileName(e.Data) is string path)SelectArchive(path);
    }
    public void SelectArchive(string path,bool copy=false)
    {
        if(Installing)return;
        Documents.Visibility=Visibility.Collapsed;
        Guide.Visibility=Visibility.Visible;
        Agreement.IsChecked=false;
        selected=null;
        try
        {
            var file=copy?edition.Previous("Search",path):edition.Identify(path);
            if(file.Role!="Search")throw new InvalidDataException();
            selected=file;
            Info.Text="";
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            Info.Text=copy?TextOf("旧库中没有可复用的同版组件。请改用独立组件包。"):TextOf("请选择完整的智能检索包 Shijing-Search-2.sjpack。稍后可在组件中选装图片说明。");
        }
        Network.Configure(edition,"Search",selected==null && !Reusable);
        Describe();
        Guide.ScrollToEnd();
    }
    void ConfirmChanged(object sender,RoutedEventArgs e)
    {
        if(Accept!=null)Accept.IsEnabled=room && Agreement.IsChecked==true && !Installing && Network.Plan is not {EnoughSpace:false};
    }
    void Later(object sender,RoutedEventArgs e)
    {
        if(Installing)return;
        edition.ChooseBasic();
        Close();
    }
    void ReadTerms(object sender,RoutedEventArgs e)=>ShowText(false);
    void ReadNotices(object sender,RoutedEventArgs e)=>ShowText(true);
    void HideDocument(object sender,RoutedEventArgs e)
    {
        Documents.Visibility=Visibility.Collapsed;
        Guide.Visibility=Visibility.Visible;
    }
    void ShowText(bool licenses)
    {
        try
        {
            Items.ItemsSource=licenses?edition.Documents():new[]{TextOf("使用和隐私说明")};
            if(Items.Items.Count==0)throw new InvalidDataException();
            Items.SelectedIndex=0;
            Guide.Visibility=Visibility.Collapsed;
            Documents.Visibility=Visibility.Visible;
        }
        catch(Exception){Info.Text=TextOf("未能读取随包说明，请核对完整安装目录。");}
    }
    void ChangeDocument(object sender,SelectionChangedEventArgs e)
    {
        if(Items.SelectedItem is not string selected)return;
        try
        {
            if(selected==TextOf("使用和隐私说明"))
            {
                using var stream=typeof(SmartWelcome).Assembly.GetManifestResourceStream("Shijing.SmartTerms.md")!;
                using var reader=new StreamReader(stream);
                var part=reader.ReadToEnd().ReplaceLineEndings("\n").Split("\n## ");
                Original.Text=part[IsEnglish?2:1].Trim();
            }
            else Original.Text=edition.Document(selected);
            Original.ScrollToHome();
        }
        catch(Exception){Original.Text=TextOf("未能读取随包说明，请核对完整安装目录。");}
    }
    void PauseDownload(object sender,RoutedEventArgs e){pause=true;work?.Cancel();}
    void Stop(object sender,RoutedEventArgs e)=>work?.Cancel();
    async void AcceptClick(object sender,RoutedEventArgs e)
    {
        if(!Accept.IsEnabled || Agreement.IsChecked!=true || Installing)return;
        var plan=Network.Plan;
        if(selected==null && !Reusable && plan==null)
        {
            if(ShowActivated)PickArchive(sender,e);
            else Info.Text=Origin.Text;
            return;
        }
        using var source=new CancellationTokenSource();
        work=source;
        pause=false;
        Network.IsEnabled=false;
        HideDocument(sender,e);
        Decision.Visibility=Visibility.Collapsed;
        Working.Visibility=Visibility.Visible;
        Terms.IsEnabled=Licenses.IsEnabled=Reuse.IsEnabled=false;
        Progress.Value=0;
        Operation.Text=TextOf("正在准备离线组件…");
        Info.Text="";
        var display=new Progress<Shijing.Contracts.SetupProgress>(p=>{
            if(work!=source)return;
            Progress.Value=100d*p.Done/Math.Max(1,p.Total);
            Percent.Text=$"{Progress.Value:N0}%";
            Operation.Text=PackDrop.Phase(p.Stage)+"    EmbeddingGemma 2";
        });
        try
        {
            if(plan!=null)
            {
                PauseTransfer.Visibility=Visibility.Visible;
                var progress=new Progress<TransferProgress>(p=>{
                    if(work!=source || PauseTransfer.Visibility!=Visibility.Visible)return;
                    Progress.Value=100d*p.Done/Math.Max(1,p.Total);
                    Percent.Text=$"{Progress.Value:N0}%";
                    Operation.Text=DownloadChoice.Describe(p);
                });
                selected=await edition.AcquireAsync(plan,progress,source.Token);
                PauseTransfer.Visibility=Visibility.Collapsed;
                Network.Configure(edition,"Search",false);
                Describe();
            }
            await edition.AgreeAsync(display,source.Token,selected?.Path,selected?.Installed==true);
            EnabledHere=true;
        }
        catch(OperationCanceledException){Info.Text=pause?TextOf("已暂停。确认后从已核验的部分继续。"):TextOf("已取消。可继续使用名称搜索，稍后再启用。");}
        catch(Exception) when(plan!=null && selected==null)
        {
            Info.Text=TextOf("下载未完成。可重试、切换来源或从本机安装。");
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            Info.Text=TextOf("未能启用。请核对组件包、磁盘空间和账户权限，可重新选择文件。");
        }
        catch(Exception){Info.Text=TextOf("智能搜索尚未启用，请先使用名称搜索。");}
        finally
        {
            work=null;
            Working.Visibility=Visibility.Collapsed;
            Decision.Visibility=Visibility.Visible;
            Terms.IsEnabled=Licenses.IsEnabled=Reuse.IsEnabled=true;
            Network.IsEnabled=true;
            PauseTransfer.Visibility=Visibility.Collapsed;
            if(plan!=null && selected==null)Network.Refresh();
        }
        if(EnabledHere)Close();
        else
        {
            Agreement.IsChecked=false;
            Guide.ScrollToEnd();
        }
    }
}

public partial class MainWindow
{
    public async Task OfferIntelligenceAsync()
    {
        if(Model.Intelligence is not {Accepted:false} settings || !Model.Local || settings.Busy)return;
        if(Panel!=null || Model.Scanning || Model.Saving || Model.BackingUp || Model.PendingOperation!=null ||
           Application.Current.Windows.OfType<MainWindow>().Count()>1)
        {
            Model.Notify(TextOf("请先完成当前任务并关闭其他拾景窗口，再启用智能搜索。"));
            return;
        }
        var dialog=new SmartWelcome(settings,Model.Storage()?.Free??0){Owner=this};
        Panel=dialog;
        try
        {
            if(ShowActivated)dialog.ShowDialog();
            else
            {
                dialog.ShowActivated=false;
                dialog.WindowStartupLocation=WindowStartupLocation.Manual;
                dialog.Left=dialog.Top=-16000;
                var closed=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                dialog.Closed+=(_,_)=>closed.TrySetResult();
                dialog.Show();
                await closed.Task;
            }
        }
        finally{if(Panel==dialog)Panel=null;}
        if(!IsLoaded)return;
        if(!dialog.EnabledHere)
        {
            Model.Notify(settings.PreferenceError?TextOf("选择未保存。可按名称或路径查找。"):TextOf("可按名称查找，稍后点搜索框左侧的模式按钮启用智能搜索。"));
            return;
        }
        try {await Model.ActivateSmartAsync();}
        catch(Exception){Model.Notify(TextOf("已安装组件，请重新打开拾景完成连接。"));}
    }
}
