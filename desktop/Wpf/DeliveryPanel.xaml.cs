using System.Windows;
using System.Windows.Controls;
using Shijing.Presentation;

namespace Shijing.Wpf;

// Composition requires an authenticated, explicitly capable session.
public partial class DeliveryPanel : UserControl
{
    readonly Delivery model;
    readonly CancellationTokenSource lifetime=new();
    public bool Busy{get;private set;}
    public DeliveryPanel(Delivery model)
    {
        this.model=model;
        InitializeComponent();
        Unloaded+=(_,_)=>lifetime.Cancel();
        Draw();
    }
    public Task OpenAsync()=>Run(model.ConnectAsync);
    void Draw()
    {
        var current=model.Current;
        Project.Text=current?.Target??TextOf("等待本机核心核对目标");
        State.Text=model.State;
        Figures.Text=current==null?"":Phrase($"新增 {current.Added} 份    复用 {current.Reused} 份    {ulong.Parse(current.Bytes):N0} 字节");
        Files.ItemsSource=current?.Names;
        Receipt.Text=current==null?"":Phrase($"批次  {current.Operation}\n证据  {current.Proof}");
        Request.Content=model.Action+"…";
        Request.Visibility=model.Next!=null&&!model.Pending?Visibility.Visible:Visibility.Collapsed;
        Confirm.Content=TextOf("确认")+model.Action;
        Confirm.Visibility=Cancel.Visibility=model.Pending?Visibility.Visible:Visibility.Collapsed;
        Refresh.Visibility=model.Pending?Visibility.Collapsed:Visibility.Visible;
        Request.IsEnabled=Confirm.IsEnabled=Cancel.IsEnabled=Refresh.IsEnabled=!Busy;
        Hint.Text=Busy?TextOf("正在核对，请等待本次操作返回。"):model.Unknown?TextOf("结果未确认。请查询原操作，避免重复写入。"):
            model.Pending?Phrase($"请核对目标和包路径。确认后将{model.Action}，15 分钟内有效。"):
            TextOf("同名文件不会被覆盖。撤回只处理本批仍能证明身份的新增文件。");
    }
    async Task Run(Func<CancellationToken,Task> action)
    {
        if(Busy)return;
        Busy=true;Draw();
        try{await action(lifetime.Token);}
        catch(Exception){ /* The presentation model keeps the operation and requires a read-back. */ }
        finally{Busy=false;Draw();}
    }
    async void Ask(object sender,RoutedEventArgs e)=>await Run(model.PrepareAsync);
    async void CancelClick(object sender,RoutedEventArgs e)=>await Run(model.CancelAsync);
    async void ConfirmClick(object sender,RoutedEventArgs e)=>await Run(model.ConfirmAsync);
    async void RefreshClick(object sender,RoutedEventArgs e)=>await Run(model.RefreshAsync);
}
