using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;
public partial class MainWindow
{
    async void ExtensionsClick(object sender,RoutedEventArgs e)=>await RunAsync(()=>ShowExtensionsAsync());
    public async Task ShowExtensionsAsync(string? selected=null)
    {
        if(!Model.CanUseExtensions || !IsLoaded)return;
        var asset=Model.Detail?.Item;
        var box=new StackPanel();
        var dialog=Sheet(TextOf("只读扩展"),740,600,box);
        var message=Text("",13);
        message.Foreground=(Brush)FindResource("Accent");
        box.Children.Add(Text(asset?.Name??TextOf("管理只读扩展"),20));
        box.Children.Add(Text(TextOf("检查包仅声明数值规则。内置进程只接收需要的读数，不向扩展提供原件、路径或工程权限。"),13));
        box.Children.Add(message);
        var toolbar=new WrapPanel();
        var rows=new StackPanel();
        var result=new StackPanel();
        box.Children.Add(toolbar);box.Children.Add(result);box.Children.Add(rows);
        string? running=null;
        bool busy=false;
        CheckEntry[] list=[];
        async Task Cancel()
        {
            if(running is not {} id)return;
            running=null;
            try{await Model.StopValidationAsync(id);}
            catch(Exception){/* Late results are ignored even if the worker has already exited. */}
        }
        dialog.Closed+=async(_,_)=>await Cancel();
        async Task Perform(Func<Task> act)
        {
            if(busy || !dialog.IsLoaded)return;
            busy=true;rows.IsEnabled=false;toolbar.IsEnabled=false;
            try
            {
                result.Children.Clear();message.Text="";
                await act();
            }
            catch(CoreError ex)
            {
                message.Text=ex.Code switch
                {
                    "CapabilityDenied"=>TextOf("版本或权限不兼容，请检查声明。"),
                    "ListExpired"=>TextOf("检查已取消"),
                    "InvalidInput" or "Blocked"=>TextOf("格式、摘要或升级顺序不符合要求，请核对文件。"),
                    "ProviderUnavailable"=>TextOf("检查器未按时返回，可停用后重试。"),
                    _=>ex.Message
                };
            }
            catch(OperationCanceledException){message.Text=TextOf("检查已取消");}
            catch(Exception){message.Text=TextOf("无法读取检查包，请选择本地 .sjcheck 文件。");}
            finally{busy=false;rows.IsEnabled=true;toolbar.IsEnabled=true;}
        }
        Button Control(string label,string name,Func<Task> act)
        {
            var button=new Button{Content=label,Name=name,Margin=new Thickness(3)};
            button.Click+=async(_,_)=>await Perform(act);return button;
        }
        string Rules(CheckPackage p)=>string.Join("    ",p.Rules.Select(rule=>
            Workspace.Measurement(rule.Field)+"   "+rule.Low.ToString("N0")+" – "+rule.High.ToString("N0")+(rule.Required?" *":"")));
        void Preview(CheckPackage info,string file)
        {
            var prior=list.SingleOrDefault(i=>i.Id==info.Id);
            result.Children.Add(Text(info.Id+"    v"+info.Version+"    /    "+info.Publisher,16));
            result.Children.Add(Text(Rules(info),13));
            result.Children.Add(Text("SHA-256  "+info.Digest,12));
            if(prior!=null && (prior.Version>=info.Version || prior.Info?.Publisher!=info.Publisher))
            {
                message.Text=TextOf("已安装同名检查包。更新需同一发布者及更高版本号。");return;
            }
            result.Children.Add(Text(TextOf("请自行核对发布者与摘要。安装或升级后默认停用，星号代表必须有读数。"),13));
            var submit=Control(prior==null?TextOf("确认安装"):TextOf("确认升级"),"InstallValidator",async()=>{
                await Model.SetExtensionAsync(info.Id,prior?.Generation??"0","install",file,info.Digest);
                await Refresh();
            });
            submit.Style=(Style)FindResource("Primary");
            result.Children.Add(submit);
        }
        async Task Check(CheckEntry row)
        {
            if(asset==null || Model.Detail?.Item.AssetId!=asset.AssetId)return;
            var id=Guid.NewGuid().ToString("N");
            running=id;
            var stop=ActionButton(TextOf("取消检查"),async(_,_)=>{message.Text=TextOf("检查已取消");await Cancel();});
            result.Children.Add(stop);
            try
            {
                var report=await Model.ValidateAsync(row,asset,id);
                if(running!=id || !dialog.IsLoaded)return;
                result.Children.Add(Text(TextOf("本次检查")+"   ·   "+asset.Name,16));
                foreach(var line in report.Notes)
                {
                    var v=Text(Workspace.Measurement(line.Field)+"   ·   "+(line.Value?.ToString("N0")??"—")+
                        "    "+Workspace.ReadingStatus(line.Status),14);
                    if(line.Status is "high" or "low" or "unknown")v.Foreground=(Brush)FindResource("Accent");
                    v.Name="ValidationNote";
                    result.Children.Add(v);
                }
            }
            finally{running=null;result.Children.Remove(stop);}
        }
        async Task Refresh()
        {
            list=await Model.ValidatorsAsync();
            if(!dialog.IsLoaded)return;
            rows.Children.Clear();
            if(list.Length==0)rows.Children.Add(Text(TextOf("未安装检查包。可从本机选择 .sjcheck 示例或团队规则。")));
            foreach(var entry in list)
            {
                var panel=new StackPanel{Margin=new Thickness(0,12,0,8)};
                panel.Children.Add(Text(entry.Id+"   v"+entry.Version+"   ·   "+(entry.Enabled?TextOf("已启用"):TextOf("已停用")),16));
                if(entry.Info is {} info)
                {
                    panel.Children.Add(Text(info.Publisher+"   ·   "+Rules(info),13));
                    panel.Children.Add(Text("SHA-256  "+info.Digest,12));
                }
                if(entry.Failures>=3 || entry.Info==null)panel.Children.Add(Text(TextOf("检查器已隔离，请核对版本或重新安装。")));
                var actions=new WrapPanel();
                if(entry.Info!=null)
                {
                    actions.Children.Add(Control(entry.Enabled?TextOf("停用"):TextOf("启用"),"ToggleValidator",async()=>{
                        await Model.SetExtensionAsync(entry.Id,entry.Generation,entry.Enabled?"disable":"enable");await Refresh();
                    }));
                    if(asset!=null && entry.Enabled)actions.Children.Add(Control(TextOf("检查当前物件"),"RunValidator",()=>Check(entry)));
                }
                var remove=Control(TextOf("卸载"),"RemoveValidator",()=>{
                    result.Children.Add(Text(TextOf("将移除本机规则，不会删除资产或原始检查包。")+"  "+entry.Id));
                    result.Children.Add(Control(TextOf("确认卸载"),"ConfirmRemoval",async()=>{
                        await Model.SetExtensionAsync(entry.Id,entry.Generation,"remove");await Refresh();
                    }));
                    return Task.CompletedTask;
                });
                actions.Children.Add(remove);
                panel.Children.Add(actions);
                rows.Children.Add(panel);
            }
        }
        toolbar.Children.Add(Control(TextOf("从本机选择检查包…"),"LoadValidator",async()=>{
            var picker=new Microsoft.Win32.OpenFileDialog{CheckFileExists=true,AddToRecent=false,Filter="Shijing (*.sjcheck)|*.sjcheck"};
            if(picker.ShowDialog(dialog)==true)Preview(await Model.PreviewExtensionAsync(picker.FileName),picker.FileName);
        }));
        toolbar.Children.Add(Control(TextOf("刷新"),"ListValidators",Refresh));
        await Perform(async()=>{
            await Refresh();
            if(selected!=null)Preview(await Model.PreviewExtensionAsync(selected),selected);
        });
    }
}
