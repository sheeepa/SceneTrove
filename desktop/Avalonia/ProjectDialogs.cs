using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static partial class ProjectDialogs
{
    static string Host(TargetDescription t)=>t.Host=="ue"?"UE":"Blender";
    static string Name(TargetDescription t)=>$"{Host(t)} {t.Version}    ·    {t.Label}    ·    {t.Id[..8]}";
    static string Note(string reason)=>reason switch
    {
        "copy_not_approved"=>Say("请先核实用途、复制许可和凭据","Check usage, copying rights and supporting evidence"),
        "missing_dependency" or "incomplete_dependencies" or "blocked_dependency"=>
            Say("依赖缺失或受阻，查看依赖与版本","Check missing or blocked dependencies"),
        "engine_mismatch"=>Say("引擎版本不兼容","Incompatible engine version"),
        "unknown_engine"=>Say("来源版本不明，需进一步核对","Unconfirmed source version"),
        "unknown_mount" or "missing_mount" or "missing_plugin"=>Say("请核对挂载和所需插件","Check mount and plug-in availability"),
        "native_requires_ue"=>Say("原生包只适用于 UE","Native packages require UE"),
        "unsupported_target" or "unsupported_format" or "unsupported_file"=>Say("该目标或格式尚未支持","Unsupported target or format"),
        "mapping_conflict" or "target_changed"=>Say("目标同名或已改动，保留原有对象","Name conflict or changed target. Existing objects stay in place."),
        "dynamic_unknown"=>Say("动态引用待宿主核对","Dynamic references need a host check"),
        "scripted_asset"=>Say("含脚本信息，需在宿主确认","Review script metadata in the host"),
        "over_spec"=>Say("实测值超出默认预设的范围","A measurement is outside the default range"),
        "unknown_spec"=>Say("默认预设所需的读数不全","Required measurements are missing"),
        "unknown_slots"=>Say("材质槽未知","Material slots unknown"),
        "unknown_dimensions"=>Say("部分尺寸未知","Some dimensions are unknown"),
        "needs_reconcile"=>Say("先核实上次操作","Reconcile the prior operation first"),
        _=>reason
    };

    static async Task<TargetDescription?> CreateAsync(Window owner,IProjectDelivery service)
    {
        var host=new ComboBox {ItemsSource=new[]{"UE 5","Blender 4"},SelectedIndex=0,MinWidth=136};
        var version=new TextBox {Text="5.4",MaxLength=16,Width=120};
        host.SelectionChanged+=(_,_)=>version.Text=host.SelectedIndex==0?"5.4":"4.3";
        var project=new TextBox {PlaceholderText=Say("工程显示名","Project label"),MaxLength=64};
        var folder=new TextBox {Text="Props",MaxLength=160};
        var plugins=new TextBox {PlaceholderText=Say("模拟已具备的插件挂载，逗号分隔","Available simulated plug-in mounts, comma-separated")};
        host.SelectionChanged+=(_,_)=>plugins.IsVisible=host.SelectedIndex==0;
        var content=Stack(Text(Say("仅创建本次会话使用的模拟目标，不打开软件或工程。版本及插件由你指定，未连接真实宿主。",
            "Create a simulated target for this session. The version and mounts are assumed. No host or project opens."),true),
            Line(host,version),project,Text(Say("工程内的相对目录","Relative destination")),folder,plugins);
        if(!await ShowAsync(owner,Say("添加模拟目标","Add simulated target"),content,Say("确认目标","Confirm target"),
            608,484,()=>!string.IsNullOrWhiteSpace(project.Text) && !string.IsNullOrWhiteSpace(folder.Text)))return null;
        bool ue=host.SelectedIndex==0;
        return service.Connect(new(ue?"ue":"blender",version.Text??"",project.Text!,folder.Text!,"native",
            ue?(plugins.Text??"").Split([',','，'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries):[]));
    }

    public static async Task<string?> OpenAsync(Window owner,StudioShell model,string? client=null)
    {
        var app=model.Projects??throw new ReadFailure("not_available");
        var selected=await model.SelectedReferencesAsync();
        if (app is IHostExchange exchange)
        {
            var method=new ComboBox { HorizontalAlignment=HorizontalAlignment.Stretch, SelectedIndex=0,
                ItemsSource=new[] {
                    Say("离线预查或模拟","Offline review or simulation"),
                    Say("Blender / UE · 复制所选到新归档","Blender / UE · Prepare a new archive"),
                    Say("Blender / UE · 核实重开回执","Blender / UE · Verify a reopen receipt"),
                    Say("导出原件副本","Export original copies"),
                    Say("导出原件与依赖","Export originals and dependencies"),
                    Say("工程使用历史","Project usage history")
                }.Take(client==null?6:5).Append(Say("发送到已连接的工程…","Send to a connected project…")).ToArray() };
            var body=Stack(method,Text(Say("Blender 可收取自包含静态 GLB 和 PNG。UE 可收取独立 FBX 与 PNG。迁移原生静态网格请选择已连接的 UE 工程。在宿主中另行确认。回执仅记录历史。",
                "Use self-contained static GLB and PNG for Blender, or one FBX and a PNG for UE. To transfer native static meshes choose a connected UE project. Confirm in the host. Receipts record history."),true));
            if(!await ShowAsync(owner,Say("工程交付","Project delivery"),body,Say("继续","Continue"),630,340))return null;
            if(method.SelectedIndex==(client==null?6:5))return await SendAsync(owner,model,exchange,selected,client);
            if(method.SelectedIndex>0)return await HostAsync(owner,model,exchange,selected,method.SelectedIndex,client);
        }
        var active=app.Targets();
        var targets=active.Concat(app.SavedTargets()).ToArray();
        bool whole=false,simulate=false;
        TargetDescription? destination=null;
        if(targets.Length>0)
        {
            var choose=new ComboBox {ItemsSource=targets.Select(t=>Name(t)+(t.Session==""?Say(" · 重新连接"," · reconnect"):"")).Append(Say("添加模拟目标…","Add simulated target…")).ToArray(),
                SelectedIndex=targets.Length==1 && active.Length==1?0:-1,PlaceholderText=Say("选择一个工程","Choose one project"),
                HorizontalAlignment=HorizontalAlignment.Stretch};
            var action=new ComboBox {ItemsSource=new[]{Say("仅核对计划","Review only"),
                Say("预查后演练交付","Review and simulate delivery"),Say("断开所选目标","Disconnect selected target")},
                SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            var group=new CheckBox {Content=Say("包含所在来源分组的全部物件","Include every object in the selected source groups")};
            if(!await ShowAsync(owner,Say("选择离线目标","Choose offline target"),Stack(choose,action,group,
                Text(Say("演练只写应用内部的模拟记录，不向工程复制文件。","Simulation records are local to this app. No files are copied to a project."),true)),
                Say("继续","Continue"),638,357,()=>choose.SelectedIndex>=0 &&
                    (action.SelectedIndex!=2 || choose.SelectedIndex<active.Length)))return null;
            if(choose.SelectedIndex<targets.Length)destination=targets[choose.SelectedIndex];
            if(action.SelectedIndex==2)
            {
                app.Disconnect(destination!.Session);
                return null;
            }
            if(destination is {Session:""})destination=app.Reconnect(destination.Id);
            whole=group.IsChecked==true;
            simulate=action.SelectedIndex==1;
        }
        destination??=await CreateAsync(owner,app);
        if(destination==null)return null;
        var plan=await app.PreviewAsync(destination.Session,selected,whole,default,client);
        if(!await ReviewAsync(owner,app,plan,client,simulate))return null;
        if(simulate)
        {
            if(client!=null)app.ApproveSimulation(plan.Ticket,client);
            else await ReportAsync(owner,await app.SimulateAsync(plan.Ticket,default));
        }
        else if(client==null)
        {
            await app.RecordAsync(plan.Ticket,default);
            model.Desk.Notify(Say("已复核离线计划，未写入工程。","Offline review complete. No project files were written."));
        }
        return plan.Ticket;
    }

    internal static async Task<bool> ReviewAsync(Window owner,IProjectDelivery app,ProjectPreview plan,string? client,bool simulate=false)
    {
        var body=Stack(Text(Name(plan.Target)),Text(Say("离线模拟 · 未连接宿主 · 不会写入工程",
            "Offline simulation · No host connection or project writes"),true));
        if(simulate)body.Children.Add(Text(Say("演练仅更新模拟记录。受阻条目保持原状，结果不证明宿主已导入。",
            "Only the simulated records change. Blocked items stay in place. This is not proof of host import.")));
        if(client!=null)body.Children.Add(Text(Say("本次委托的配对码   ","Paired connection   ")+client));
        var counts=Text(Say($"拟新增 {plan.NewFiles}    可复用 {plan.Reused}    受阻 {plan.Blocked}    {plan.Bytes:N0} 字节",
            $"New {plan.NewFiles}    Reuse {plan.Reused}    Blocked {plan.Blocked}    {plan.Bytes:N0} bytes"));
        counts.FontWeight=FontWeight.SemiBold;
        body.Children.Add(counts);
        var rows=new ListBox {ItemsSource=plan.Files.Select(f=>
            (f.Action=="blocked"?Say("受阻","Blocked"):f.Action=="reuse"?Say("复用","Reuse"):Say("新增","New"))+
            $"     {f.Name}    ·    {f.Format.ToUpperInvariant()}    ·    {f.Asset.AssetId[..8]}").ToArray(),
            Height=Math.Clamp(plan.Files.Length*27+6,40,132),SelectedIndex=0};
        var detail=Text("");
        void Display()
        {
            if(rows.SelectedIndex<0)return;
            var f=plan.Files[rows.SelectedIndex];
            string unknown=Say("未知","unknown");
            string sizes=f.Dimensions.Length==0?unknown:string.Join(" × ",f.Dimensions.Select(x=>x?.ToString()??"?"))+" mm";
            detail.Text=(f.Mapping==""?unknown:f.Mapping)+"\n"+
                Say($"依赖 {f.Dependencies}    材质槽 {f.Slots?.ToString()??unknown}    尺寸 {sizes}",
                    $"Dependencies {f.Dependencies}    Slots {f.Slots?.ToString()??unknown}    Size {sizes}")+
                string.Concat(f.Blockers.Concat(f.Warnings).Select(x=>"\n"+Note(x)));
        }
        rows.SelectionChanged+=(_,_)=>Display();
        Display();
        body.Spacing=9;
        body.Children.Add(rows);
        body.Children.Add(detail);
        var details=new Expander {Header=Say("查看离线计划 JSON","Inspect offline JSON"),
            Content=new TextBox {Text=app.Describe(plan.Ticket),IsReadOnly=true,AcceptsReturn=true,
                TextWrapping=TextWrapping.Wrap,MaxHeight=170}};
        body.Children.Add(details);
        bool applicable=!simulate || plan.NewFiles+plan.Reused>0;
        var action=simulate?(client==null?Say("确认演练","Simulate"):Say("批准一次演练","Approve simulation")):
            client==null?Say("复核计划","Verify plan"):Say("批准一次预查","Approve one review");
        return await ShowAsync(owner,Say("工程交付预查","Project preflight"),body,applicable?action:null,720,598) && applicable;
    }
}
