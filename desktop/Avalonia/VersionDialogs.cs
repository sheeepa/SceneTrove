using Avalonia.Controls;
using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class StudioWindow
{
    internal WindowsLayout? Layout {get;init;}

    async Task VersionAsync()
    {
        var info=Model.Sheets!.Build;
        var review=Text(Say("仅核对本地程序和指南。摘要不能单独证明发行者身份。",
            "Check local app files and guides. Hashes alone cannot prove publisher identity."),true);
        var check=Button(Say("核对程序文件","Check application files"));
        check.IsEnabled=Layout!=null && Path.GetFileName(Layout.Program).Equals("App",StringComparison.OrdinalIgnoreCase);
        check.Click+=async(_,_)=>
        {
            check.IsEnabled=false;
            try
            {
                var count=await Layout!.CheckPayloadAsync(default);
                review.Text=Say($"已核对 {count} 个文件。未更改个人资料。",$"{count} files verified. Personal data unchanged.");
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or ReadFailure or ArgumentException)
            {
                review.Text=Say("文件缺失、占用或与清单不符。请保留现有资料，在独立位置核对原离线包。",
                    "A file is missing, busy or different. Keep your data and verify the original package separately.");
            }
            finally {check.IsEnabled=true;}
        };
        string mode=info.Distribution switch
        {
            "portable"=>Say("便携版","Portable"),
            "installed-layout"=>Say("安装版目录","Installed layout"),
            _=>Say("本机体验","Local build")
        };
        var panel=Stack(Text("SceneTrove   "+info.Version+"   ·   "+mode),
            Text($"{info.Runtime}     {info.Architecture}     "+Say($"资料库格式 {info.LibraryFormat}",$"Library format {info.LibraryFormat}"),true),
            Text(WindowsLayout.Stable(info.Version)
                ? Say("请在 Windows 文件属性中核验发行者和数字签名。公开更新已关闭，不会联网检查或下载。",
                    "Verify the publisher and digital signature in Windows file properties. Online updates are off.")
                : Say("本机离线候选，未签名。公开更新已关闭。不联网检查或下载。",
                    "Unsigned local build. Public updates are off. No online checks or downloads."),true),
            check,review,
            Text(Say("更换版本前请结束任务并关闭连接，保留旧程序和匹配备份。旧版不能读取新版库时，请用旧程序将升级前的备份恢复到新位置。",
                "Finish jobs and disconnect clients before switching. Keep the earlier app and its matching backup. If the older app cannot open a new library, restore its pre-upgrade backup separately."),true));
        if(Layout!=null)
        {
            panel.Children.Add(Text(Say("设置   ","Settings   ")+Layout.Account));
            panel.Children.Add(Text(Say("模型   ","Models   ")+Layout.Models));
            panel.Children.Add(Text(Say("缓存   ","Cache   ")+Layout.Cache));
        }
        if(await ShowAsync(this,Say("版本与恢复","Version and recovery"),panel,Say("预览诊断信息","Preview diagnostics"),660,566))
            await DiagnosticsAsync(this,Model);
    }

    internal static async Task<string?> DiagnosticsAsync(Window owner,StudioShell model,string? code=null)
    {
        var parent=await FolderAsync(owner,Say("选择独立的诊断输出位置","Choose a separate destination for diagnostics"));
        if(parent==null)return null;
        var app=model.Sheets!;
        var plan=await app.PreviewDiagnosticsAsync(parent,default,code);
        var review=Stack(Text(plan.File),Text(plan.Text),Text(Say("只在本机保存以上内容，不会自动上传。",
            "Only this information is saved locally. No automatic upload."),true));
        if(code!=null)review.Children.Add(Text(Say("仅批准本次导出，配对码   ","Approve this one export · pairing code   ")+code));
        if(!await ShowAsync(owner,Say("核对诊断信息","Review diagnostics"),review,
            code==null?Say("保存到本机","Save locally"):Say("批准一次","Approve once"),665,500))return null;
        if(code==null)
        {
            await app.ApplyAsync(plan.Ticket,default);
            model.Desk.Notify(Say("已保存诊断文件   ","Saved diagnostics   ")+plan.File);
        }
        return plan.Ticket;
    }
}
