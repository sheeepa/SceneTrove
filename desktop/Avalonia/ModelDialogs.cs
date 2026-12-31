using Avalonia.Controls;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed class ModelDialogs(Window owner,StudioShell shell)
{
    IModelCenter Models=>shell.Models??throw new ReadFailure("model_unavailable");
    static string Role(string role)=>role switch
    {
        "Search"=>Say("图文检索 · EmbeddingGemma 2","Search · EmbeddingGemma 2"),
        "Weights"=>Say("模型权重","Model weights"),
        "Caption"=>Say("图片描述 · Qwen3-VL 2B","Caption · Qwen3-VL 2B"),
        "Accelerator"=>Say("独显加速 · 仅建库","GPU · indexing only"),_=>role
    };
    static string Info(ModelIndexInfo? index)=>index==null?"—":
        $"{index.ProfileId}   {index.Documents:N0} / {index.Eligible:N0}   "+Say($"图像 {index.Pictures:N0}",$"{index.Pictures:N0} images")+
        (index.PreviousEncoding?Say("   旧编码 · 重建可更新","   Legacy encoding · rebuild to update"):"")+
        (index.Current?"":Say("   待复核","   Needs review"));

    public async Task OpenAsync()
    {
        var status=await Models.StatusAsync(default);
        var jobs=shell.Jobs??throw new ReadFailure("not_available");
        var job=await jobs.InspectAsync(default);
        var body=Stack(Text(Say("日常查询使用 CPU。组件由你选择本机文件，未启用时可按名称浏览。权重和推理运行时分开核验。",
            "Daily queries use the CPU. Select a verified local component. Name search is always available."),true));
        var operations=new List<(string Label,string Command,ModelComponent? Component)>
            {(Say("导入离线包或自备模型…","Import a component or custom model…"),"import",null)};
        operations.Add((Say("只读复用已安装的组件目录…","Reuse an installed component folder…"),"reuse",null));
        if(status.Components.Any(c=>c.Role=="Search" && c.Enabled))
            operations.Add((Say("核验本地 Hugging Face 模型目录…","Verify a local Hugging Face model folder…"),"native",null));
        foreach(var item in status.Components)
        {
            var name=Role(item.Role);
            if(item.State=="Unverified")
            {
                body.Children.Add(Text(name+"     "+Say("当前版本未验证，已停用","Unverified in this build. Disabled.")));
                continue;
            }
            string state=item.Enabled?Say("启用","On"):item.State=="Missing"?Say("未安装","Not installed"):Say("停用","Off");
            body.Children.Add(Text(name+"     "+state));
            if(item.State!="Missing") operations.Add(((item.Enabled?Say("停用 ","Disable "):Say("启用 ","Enable "))+name,"toggle",item));
        }
        body.Children.Add(Text(Say("当前索引    ","Current    ")+Info(status.Active)+"\n"+
            Say("上一代    ","Previous    ")+Info(status.Previous)+"\n"+Say("检查点    ","Checkpoint    ")+Info(status.Pending),true));
        if(status.Profiles.Length>0)operations.Add((Say("建立或继续索引，完成后切换","Build or resume an index and switch when ready"),"build",null));
        if(Models is IModelResidency)operations.Add((Say("释放空闲推理进程","Release idle inference workers"),"release",null));
        if(Models is IInteractiveCpu cpu && (cpu.EditorAllowed || status.Profiles.Length>0))
            operations.Add((cpu.EditorAllowed?Say("停止与当前 UE 同时查找","Stop searching beside the current UE editor"):
                Say("允许在当前 UE 打开时用 CPU 查找…","Allow CPU search beside the current UE editor…"),"editor",null));
        if(status.Previous!=null)operations.Add((Say("回退到上一代","Roll back to previous index"),"rollback",null));
        var menu=new ComboBox {ItemsSource=operations.Select(o=>o.Label).ToArray(),SelectedIndex=0};
        body.Children.Add(menu);
        var profiles=new ComboBox {ItemsSource=status.Profiles.Select(p=>p.Name+"   "+p.Revision).ToArray(),SelectedIndex=0};
        var captions=new CheckBox {Content=Say("使用可选图片描述","Include optional captions"),
            IsEnabled=status.Components.Any(c=>c.Role=="Caption" && c.Enabled)};
        var auto=new CheckBox {Content=Say("来源更新后自动增量建库","Index changes automatically"),IsChecked=job.Settings.Automatic};
        body.Children.Add(profiles);body.Children.Add(captions);body.Children.Add(auto);
        if (job.State is "paused" or "cancelled" or "failed")
            body.Children.Add(Text(Say("选择相同配置重新建库，可复用已核验的进度。","Build the same profile to reuse verified work."),true));
        void Render() => auto.IsVisible=captions.IsVisible=profiles.IsVisible=menu.SelectedIndex>=0 && operations[menu.SelectedIndex].Command=="build";
        menu.SelectionChanged+=(_,_)=>Render(); Render();
        if (!await ShowAsync(owner,shell.L.Models,body,shell.L.OK,680,537) || menu.SelectedIndex<0)return;
        var picked=operations[menu.SelectedIndex];
        var reporter=new Progress<ModelProgress>(shell.Tasks.Report);
        switch(picked.Command)
        {
            case "editor":
                var control=(IInteractiveCpu)Models;
                EditorReview review;
                try {review=await control.ReviewEditorAsync(!control.EditorAllowed,default);}
                catch(ReadFailure problem) when(problem.Code=="busy")
                {
                    shell.Desk.Notify(Say("需要一个空闲的 UE 编辑器、至少 12 GiB 可用内存和 16 GiB 提交余量。请先结束着色器编译。",
                        "Use one idle UE editor with 12 GiB available memory and 16 GiB commit headroom. Wait for shader compilation to finish."));
                    return;
                }
                if(review.Enabled && !await AskAsync(owner,Say("仅本次开库","This library session only"),Say(
                    "允许桌面和已获准的客户端在当前 UE 编辑器旁使用单条 CPU 查找。后台建库继续让行。不会读取工程、授权深搜或启用显卡。",
                    "Allow single CPU queries from the desktop and existing authorized clients alongside this UE editor. Indexing still yields. No project reads, deep delegation or GPU access."),
                    Say("允许本次","Allow for this session")))return;
                await review.Confirm(default);
                shell.Desk.Notify(review.Enabled?Say("已允许当前编辑器旁的 CPU 查找。","CPU search allowed for this editor."):
                    Say("已结束本次并行查找许可。","Concurrent search permission ended."));
                return;
            case "release":
                await ((IModelResidency)Models).ReleaseIdleAsync(default);
                shell.Desk.Notify(Say("已释放空闲模型，索引与设置保留。","Released idle models. Your index and settings are unchanged."));
                break;
            case "native":
            case "reuse":
            case "import":
                string? file=picked.Command switch
                {
                    "reuse"=>await FolderAsync(owner,Say("选择 Components 下启用的组件子目录","Select an active subfolder under Components")),
                    "native"=>await FolderAsync(owner,Say("选择含 config.json 和 model.safetensors 的已核验目录",
                        "Choose a verified folder containing config.json and model.safetensors")),
                    _=>await FileAsync(owner,shell.L.Models,"*.stpack","*.stmodel")
                };
                if (file==null)return;
                var offer=await Models.InspectAsync(file,default);
                if(picked.Command=="native" && offer.Role!="Weights" || picked.Command=="reuse" && offer.Role=="Weights")
                    throw new ReadFailure("incompatible_model");
                string details=offer.Name+"   "+offer.Revision+"\n"+offer.Source+"\n"+offer.License+"\n"+
                    (picked.Command is "reuse" or "native"?Say("原位读取，不复制文件。","Read in place. No files copied."):$"{offer.Bytes/1048576d:N1} MiB")+"\n\n"+Say("请核对权重许可和运行组件各自的条款。启用后仅在本机处理获准素材。不会运行模型仓库的脚本。",
                    "Check the separate terms for weights and runtime components. Processing stays local. No model repository scripts will run.");
                if (await AskAsync(owner,Role(offer.Role),details,Say("同意并导入","Accept and import")))
                    await shell.Tasks.RunAsync(picked.Label,ct=>Models.ImportAsync(offer.Ticket,reporter,ct));
                break;
            case "build":
                if (profiles.SelectedIndex<0)return;
                var profile=status.Profiles[profiles.SelectedIndex];
                bool describe=captions.IsChecked==true;
                await jobs.ConfigureAsync(new(auto.IsChecked==true,profile.Id,describe),default);
                await jobs.RebuildAsync(default);
                shell.Desk.Notify(Say("索引已排队。","Index queued."));
                return;
            case "toggle":
                var item=picked.Component!;
                await shell.Tasks.RunAsync(picked.Label,ct=>Models.EnableAsync(item.Role,!item.Enabled,reporter,ct));
                break;
            case "rollback":
                await jobs.ConfigureAsync(job.Settings with {Automatic=false},default);
                await shell.Tasks.RunAsync(picked.Label,Models.RollbackAsync);
                break;
        }
        var current=await Models.StatusAsync(default);
        if (current.Active?.Current!=true) shell.Gallery.Mode=0;
        shell.Desk.Notify(Say("当前索引    ","Active index    ")+Info(current.Active));
    }
}
