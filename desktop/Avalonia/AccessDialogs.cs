using Avalonia.Controls;
using Avalonia.Layout;
using SceneTrove.ApplicationContracts;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed partial class AccessDialogs(Window owner, StudioShell shell)
{
    async Task<string?> ConfirmOriginalAsync(string code,bool location)
    {
        if(!shell.AnySelection || shell.Projects is not IHostExchange service)return null;
        var picks=await shell.SelectedReferencesAsync();
        if(picks.Length!=1)
        {
            await Dialogs.ShowAsync(owner,Say("请选择一件原件","Select one original"),
                Stack(Text(Say("只允许核对一个已选修订。","Only one selected revision can be reviewed."))));
            return null;
        }
        var plan=await service.PrepareOriginalAsync(picks,location,code,default);
        string title=location?Say("仅分享本机路径","Share the local path only"):Say("仅分享原件内容","Share the original bytes only");
        var confirm=new CheckBox {Content=Text(Say("已核对连接与来源，接受交出后无法收回。","I verified the client and source. Delivered data cannot be recalled."))};
        var review=Stack(Text(title),Text(code+" · "+plan.Files.Single()),Text(plan.Target,true),
            Text(Say($"只批准所选修订，共 {plan.Bytes:N0} 字节，五分钟内可按原计划重试。",
                $"This approval covers one revision of {plan.Bytes:N0} bytes. The same plan can be retried for five minutes.")),
            Text(location?Say("接收方将知道本机路径，并可能凭自身的系统权限打开文件。","The recipient will know the local path and may be able to open it with its own system permissions."):
                Say("客户端可取走这份原件。拾景不会在回复中附加系统路径。","The client can retrieve the entire file. SceneTrove omits its system path."),true),
            Text(Say("外部客户端可能把收到的资料传到云端。","External clients may send received data to the cloud."),true),confirm);
        return await Dialogs.ShowAsync(owner,title,review,Say("仅批准此项","Approve this item only"),690,515,()=>confirm.IsChecked==true)
            ?plan.Ticket:null;
    }

    async Task<string?> ConfirmMoveAsync(string code)
    {
        if(!shell.AnySelection || shell.Exchange is not ILibraryMove service)return null;
        var references=await shell.SelectedReferencesAsync();
        var parent=await FolderAsync(owner,Say("选择迁移包所在的独立目录","Choose a separate migration folder"));
        if(parent==null)return null;
        var plan=await service.PreviewMoveAsync(references,parent,default,code);
        var review=Stack(Text(Say("当前配对码 ","Current pairing code ")+code),
            ExchangeDialogs.MoveNotice(plan.Summary),Text(Path.Combine(plan.Archive.Destination,"SceneTrove.zip")),
            Text(Say("客户端只会收到完成状态。请核实其中的原件、依赖和目标。确认仅在 5 分钟内有效。",
                "Only status is returned to the client. Verify files, dependencies and destination. Valid for five minutes."),true));
        foreach(var issue in plan.Archive.Problems)review.Children.Add(Text(ExchangeDialogs.Problem(issue)));
        review.Children.Add(new ListBox {MaxHeight=270,ItemsSource=plan.Archive.Files.Select(f=>
            (f.Selected?Say("选中","Selected"):Say("依赖","Dependency"))+"  "+f.RelativePath+"  "+f.Bytes+" B").ToArray()});
        bool confirmed=await Dialogs.ShowAsync(owner,Say("确认一次迁移写入","Confirm one migration write"),review,
            plan.Archive.Ticket==null?null:Say("批准此清单","Approve this selection"),730,560);
        return confirmed?plan.Archive.Ticket:null;
    }

    public async Task ShowAsync()
    {
        var access = shell.Access;
        var status = await access.StatusAsync(default);
        var config = new TextBox { Text = status.Config, IsReadOnly = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MaxHeight = 105, AcceptsReturn = true };
        var container = Stack(Text(status.Library),config,Text(Say(
            "客户端可能把名称、尺寸和图片发给云端。确认配对码后仅选择允许分享的资产包。默认只读，最长 30 分钟。撤权无法收回已交出的信息。",
            "Your client may send names, sizes and images to the cloud. Match the pairing code and choose only approved packs. Read-only by default, up to 30 minutes. Revocation cannot recall shared data."),true));
        if (!status.Enabled)
        {
            container.Children.Add(Text(Say("开启后，客户端可调用 library_status 申请配对。再次打开本页核对配对码。",
                "Enable access, then ask the client to call library_status. Return here to approve its code.")));
            if (await Dialogs.ShowAsync(owner,shell.L.Access,container,Say("开启访问","Enable access"),640,440)) access.Enable();
            return;
        }
        var entries = new[] { Say("关闭全部访问","Disable all access") }.Concat(status.Peers.Select(p =>
            (p.Granted ? Say("撤销","Revoke") : Say("核对配对码","Review code")) + "   " + p.PairCode +
            (p.Organize ? Say(" · 整理"," · Organize") : "") + (p.CheckExport ? Say(" · 预查"," · Preflight") : "") +
            (p.SaveCollection ? Say(" · 保存集合"," · Save collections") : "") +
            (p.Basket ? Say(" · 选材篮"," · Basket") : "") +
            (p.Relationships ? Say(" · 关联"," · Relationships") : "") +
            (p.Studio!=StudioGrant.None?" · "+p.Studio:"") +
            (p.Automatic?Say(" · 常规自动执行"," · Automatic routine actions"):"") +
            (p.WorkspaceRequests?Say(" · 桌面复核请求"," · Desktop review requests"):"") +
            (p.Products?Say(" · 主包整理"," · Product packs"):"") +
            (p.Comparison?Say(" · 两库查询"," · Compare libraries"):"") +
            (p.PictureQuery?Say(" · 指定参考图"," · Reference image"):"") +
            (p.ModelJobs?Say(" · 模型任务"," · Model jobs"):"") +
            (p.DeepReview?Say(" · 可请求深搜"," · Deep review"):"") +
            (p.OriginalAccess=="path"?Say(" · 已选原件路径"," · Selected file path"):
                p.OriginalAccess=="bytes"?Say(" · 已选原件内容"," · Selected file content"):"") +
            (p.Projects?Say(" · 工程交付核对"," · Project delivery"):"") +
            (p.Sheets?Say(" · 资料交换"," · Metadata exchange"):"") +
            (p.Move?Say(" · 迁移 ZIP"," · Migration ZIP"):"") +
            (p.Backup ? Say(" · 单次备份"," · One backup") : "") +
            (p.Client==null ? "" : " · "+p.Client))).ToArray();
        var actions = new ComboBox { ItemsSource = entries, SelectedIndex = -1, PlaceholderText = Say("选择连接或关闭全部访问", "Choose a connection or disable all") };
        container.Children.Add(Text(Say("正在等待客户端申请。重新打开此页可刷新。","Listening for new requests. Reopen to refresh.")));
        container.Children.Add(actions);
        if (!await Dialogs.ShowAsync(owner,shell.L.Access,container,shell.L.OK,650,460,() => actions.SelectedIndex >= 0)) return;
        if (actions.SelectedIndex == 0) { access.Disable(); return; }
        var peer = status.Peers[actions.SelectedIndex-1];
        if (peer.Granted) { access.Revoke(peer.PairCode); return; }
        var confirm = new CheckBox { Content = Say("我已核对配对码 ","I verified this code ") + peer.PairCode };
        var comparison=new CheckBox {Content=Text(Say("允许对比本库全部可见包与另一个关闭库内选定的包，仅返回查找结果",
            "Compare all visible packs here with selected packs from one closed library. Results only.")),
            IsEnabled=shell.Exchange is IComparisonAccess};
        var picture=new CheckBox {Content=Text(Say("本次连接可用我选定的图片检索，不向客户端提供原图",
            "Allow searches with one image I select. Do not send its bytes to the client.")),IsEnabled=shell.Models!=null};
        var requests=new CheckBox {Name="PermissionWorkspace",Content=Text(Say(
            "允许请求来源、分包、收藏和封面操作。文件与剪贴板、许可、预设、模型、库管理、修复和工程操作须我逐次确认。",
            "Allow requests for sources, scans, pack rules, favorites and covers. Review files, clipboard, rights, presets, models, library, repairs and project actions individually."))};
        var jobs=new CheckBox {Content=Text(Say("全库索引状态、暂停、取消、重试、重建和释放空闲推理，需要选择全部分组",
            "Index status, pause, cancel, retry, rebuild and release idle workers. All packs required.")),
            IsEnabled=shell.Jobs!=null};
        var deep=new CheckBox {Content=Text(Say("委托此连接主动请求深搜，仅限所选包，断开即失效",
            "Allow this connection to explicitly request deep review in the selected packs until disconnected."))};
        var images = new CheckBox { Content = Say("允许逐张取得缩略图","Allow individual thumbnails") };
        CheckBox Option(string id,string zh,string en)=>new(){Name="Permission"+id,Content=Text(Say(zh,en))};
        var auto=Option("Auto","允许自动扫描、监视、分包拆合、更名、收藏与封面。解除链接等高风险操作仍逐次确认。",
            "Run scans, watch, split, merge, rename, favorites and covers automatically. Unlinking still needs approval.");
        var read=Option("Read","读取获准物件的资料、备注、使用权、收藏、集合、方案和检查结果",
            "Read metadata, notes, rights, favorites, collections, plans and checks for approved items.");
        var modify=Option("Modify","自动批量编辑资料、建议、收藏、备注、选材方案、集合与封面，每批最多 24 件",
            "Automatically edit metadata, suggestions, favorites, notes, plans, collections and covers. Up to 24 items.");
        var render=Option("Render","允许三维视角、贴图通道和像素采样，仅限获准预览",
            "Allow 3D views, texture channels and pixel samples within preview access.");
        var admin=Option("Manage","全库管理：读取健康、关系、历史、词表，自动管理任务、分析、索引、检查预设、语言和缓存。需全选包。",
            "Entire library: health, relationships, history and vocabulary. Manage jobs, analysis, index, presets, language and cache. All packs required.");
        void Requires(CheckBox child,CheckBox parent)
        {
            child.IsEnabled=false;
            parent.IsCheckedChanged+=(_,_)=>{
                child.IsEnabled=parent.IsChecked==true;
                if(!child.IsEnabled)child.IsChecked=false;
            };
        }
        Requires(auto,requests);
        Requires(render,images);
        Requires(modify,read);
        var navigate=Option("Navigate","允许在已连接 UE 工程中按获准资产包搜索、双向定位，不授予导入和工程写入权限",
            "Allow scoped UE project searches and navigation in both directions. No imports or project writes.");
        var advanced=new[]{read,modify,render,admin,auto,navigate};
        var options = status.Packs.Select(p => (p.Id, Box:new CheckBox { Content = p.Name+"   ·   "+p.Source })).ToArray();
        var info = Text(Say("最多选择 128 个包。取消将拒绝此次申请。", "Choose up to 128 packs. Cancel rejects this request."),true);
        var edit=new CheckBox {Content=Say("允许单件加标签、改展示名和撤销","Allow tag and title edits with undo")};
        var check=new CheckBox {Content=Say("允许导出预查，不提供原件或路径","Allow export preflight, without files or paths")};
        var basket=new CheckBox {Content=Say("允许查看和修改选材篮中本次获准的物件","Allow reading and editing approved basket entries")};
        var collections=new CheckBox {Content=Say("允许把获准的篮内物件保存到本库普通集合",
            "Save approved basket entries as collections in this library"),IsEnabled=false};
        basket.IsCheckedChanged+=(_,_)=>{
            collections.IsEnabled=basket.IsChecked==true;
            if(!collections.IsEnabled) collections.IsChecked=false;
        };
        var links=new CheckBox {Content=Say("允许确认同件、不同表示、拆分与撤回关联",
            "Allow explicit grouping, representation links, detaching and undo")};
        var products=new CheckBox {Content=Text(Say("允许查看和更改主包、公共资料与单件排除（不授予复制许可）",
            "Read and edit product membership, shared fields and exceptions. Copy rights remain separate.")),
            IsEnabled=shell.Products!=null};
        var backup=new CheckBox {Content=Say("仅全选时允许在本库备份一次，含全部管理记录，不传出文件",
            "All packs only. Allow one local backup of all library records. No download.")};
        var move=new CheckBox {Content=Text(Say("只准执行一次核准的迁移 ZIP，需全选包并另行核对目标与清单",
            "Create one migration ZIP. Select all packs, then review destination and files.")),
            IsEnabled=shell.AnySelection && shell.Exchange is ILibraryMove};
        var sheets=new CheckBox {Content=Text(Say("委托一次 CSV / JSON 资料交换，另行核对文件与选区",
            "Approve one CSV or JSON exchange after reviewing files and selection.")),
            IsEnabled=shell.AnySelection && shell.Sheets!=null};
        var vocabulary=new CheckBox {Content=Text(Say("委托一次词表操作，需要全部可见分组并另行核对",
            "Approve one vocabulary operation. Select every group and review the changes.")),IsEnabled=shell.Sheets!=null};
        var diagnostics=new CheckBox {Content=Text(Say("委托一次诊断导出，另行核对内容和位置",
            "Approve one diagnostic export after reviewing its content and location.")),IsEnabled=shell.Sheets!=null};
        var projects=new CheckBox {Content=Text(Say("委托一次工程预查、演练、归档或回执登记，另行确认",
            "Approve one review, simulation, archive or receipt after checking the target and selection.")),IsEnabled=shell.AnySelection && shell.Projects!=null};
        var quality=new CheckBox {Content=Text(Say("委托一次预设或报告导出，需要选择全部分组",
            "Approve one preset or report export. Select every group.")),IsEnabled=shell.Sheets!=null};
        var location=new CheckBox {Content=Text(Say("分享一件已选原件的本机路径，需单独核对",
            "Share the local path of one selected file after review.")),IsEnabled=shell.AnySelection && shell.Projects is IHostExchange};
        var original=new CheckBox {Content=Text(Say("分享一件已选原件的内容，需单独核对",
            "Share the bytes of one selected file after review.")),IsEnabled=location.IsEnabled};
        var exclusive=new[]{move,sheets,vocabulary,diagnostics,projects,quality,location,original};
        foreach(var choice in exclusive)
            choice.IsCheckedChanged+=(_,_)=>
            {
                if(choice.IsChecked==true)foreach(var other in exclusive)if(other!=choice)other.IsChecked=false;
            };
        var client=new TextBox {MaxLength=64,PlaceholderText=Say("可信客户端名称（可选）","Trusted client name (optional)")};
        var owners=access is IClientApproval trusted ? await trusted.ReceiptOwnersAsync(default) : [];
        var previous=new ComboBox {ItemsSource=new[]{Say("新连接，隔离旧回执","New connection, separate receipts")}
            .Concat(owners.Select(c=>c.Label+" · "+c.Id[..8])).ToArray(),SelectedIndex=0};
        var reuse=new CheckBox {Content=Say("已核实这是所选旧回执的客户端","I verified the client for these past receipts")};
        var scope = Stack(info,confirm,images);
        if (access is IClientApproval)
        {
            var preset=new ComboBox {Name="PermissionPreset",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0,
                ItemsSource=new[]{Say("自定义","Custom"),Say("只读访问","Read only"),Say("资产整理","Organize"),
                    Say("资产交付","Delivery"),Say("完整操作","Full access")}};
            foreach(var (box,id) in new[]{(images,"Images"),(edit,"Organize"),(check,"Checks"),
                (basket,"Basket"),(collections,"Collections"),(links,"Relations"),(products,"Products"),
                (comparison,"Comparison"),(deep,"Deep"),(picture,"Reference"),(jobs,"Jobs"),(backup,"Backup"),(projects,"Projects"),
                (location,"Location"),(original,"Original")})
                box.Name="Permission"+id;
            bool applying=false;
            var permissions=new[]{images,edit,check,basket,collections,links,products};
            foreach(var permission in permissions)
                permission.IsCheckedChanged+=(_,_)=>{if(!applying)preset.SelectedIndex=0;};
            preset.SelectionChanged+=(_,_)=>{
                int choice=preset.SelectedIndex;
                if(choice<=0)return;
                applying=true;
                try
                {
                    foreach(var extra in exclusive.Concat(advanced))extra.IsChecked=false;
                    requests.IsChecked=comparison.IsChecked=picture.IsChecked=jobs.IsChecked=deep.IsChecked=backup.IsChecked=false;
                    foreach(var permission in permissions)
                    {
                        bool allow=permission==images || (permission==check ? choice is 3 or 4 : choice is 2 or 4);
                        permission.IsChecked=allow && permission.IsEnabled;
                    }
                }
                finally {applying=false;}
            };
            foreach(var extra in exclusive.Concat(advanced).Append(requests).Append(comparison).Append(picture).Append(jobs).Append(deep).Append(backup))
                extra.IsCheckedChanged+=(_,_)=>{if(!applying)preset.SelectedIndex=0;};
            scope.Children.Insert(2,preset);
            scope.Children.Insert(3,Text(Say("选择预设后逐项复核。深搜、模型任务、备份和指定文件操作需另外勾选。",
                "Review the selected permissions. Deep review, model jobs, backup and file actions require separate approval."),true));
            scope.Children.Add(comparison);
            scope.Children.Add(picture);
            scope.Children.Add(deep);
            scope.Children.Add(jobs);
            scope.Children.Add(edit);
            scope.Children.Add(check);
            scope.Children.Add(basket);
            scope.Children.Add(collections);
            scope.Children.Add(links);
            scope.Children.Add(products);
            scope.Children.Add(requests);
            foreach(var box in advanced)scope.Children.Add(box);
            scope.Children.Add(backup);
            scope.Children.Add(move);
            scope.Children.Add(sheets);
            scope.Children.Add(vocabulary);
            scope.Children.Add(diagnostics);
            scope.Children.Add(projects);
            scope.Children.Add(location);
            scope.Children.Add(original);
            scope.Children.Add(quality);
            scope.Children.Add(client);
            scope.Children.Add(Text(Say("留空限本次连接。名称不能恢复回执。需要对账时选择旧记录，重新批准相同范围。",
                "Leave blank for one session. A label alone cannot recover receipts. Select a prior identity and approve the same scope."),true));
            if(owners.Length>0)
            {
                scope.Children.Add(previous);
                scope.Children.Add(reuse);
                previous.SelectionChanged+=(_,_)=>{reuse.IsChecked=false;client.IsEnabled=previous.SelectedIndex<=0;};
            }
        }
        foreach (var option in options) scope.Children.Add(option.Box);
        string[] Chosen() => options.Where(p => p.Box.IsChecked == true).Select(p => p.Id).ToArray();
        if (await Dialogs.ShowAsync(owner,shell.L.Access,scope,Say("按所选范围授权","Approve selection"),650,620,
            () => confirm.IsChecked == true && Chosen().Length is > 0 and <= 128 &&
                (admin.IsChecked!=true && comparison.IsChecked!=true && jobs.IsChecked!=true && backup.IsChecked!=true && move.IsChecked!=true && vocabulary.IsChecked!=true && quality.IsChecked!=true || Chosen().Length==options.Length) &&
                (previous.SelectedIndex<=0 || reuse.IsChecked==true && (edit.IsChecked==true || links.IsChecked==true || basket.IsChecked==true || products.IsChecked==true))))
        {
            ApprovedComparison? extra=null;
            if(comparison.IsChecked==true && shell.Exchange is IComparisonAccess compare)
            {
                var path=await FolderAsync(owner,Say("选择已关闭的第二个资料库","Choose a second, closed library"));
                if(path==null){access.Revoke(peer.PairCode);return;}
                var review=await compare.ReviewAsync(path,peer.PairCode,default);
                var rows=review.Offer.Packs.Select(p=>(p.Id,Box:new CheckBox {Content=Text(p.Name+" · "+p.Source)})).ToArray();
                var chooser=Stack(Text(review.Offer.DisplayName),Text(Say("只允许在此连接对比所选包。只返回可见名称、类型和属性，不提供路径、原件或写入权。",
                    "Only checked packs can be compared through this connection. No paths, files or writes."),true));
                foreach(var row in rows)chooser.Children.Add(row.Box);
                string[] Other()=>rows.Where(r=>r.Box.IsChecked==true).Select(r=>r.Id).ToArray();
                if(!await Dialogs.ShowAsync(owner,Say("核对第二个资料库","Review the second library"),chooser,
                    Say("批准只读对比","Approve read-only comparison"),660,480,()=>Other().Length is >0 and <=128))
                    {access.Revoke(peer.PairCode);return;}
                extra=await review.Approve(Other(),default);
            }
            byte[]? reference=null;
            if(picture.IsChecked==true)
            {
                var picked=await owner.StorageProvider.OpenFilePickerAsync(new()
                {
                    Title=Say("仅用于本连接检索","Search reference for this connection only"),
                    AllowMultiple=false,
                    FileTypeFilter=[new Avalonia.Platform.Storage.FilePickerFileType("PNG / JPEG")
                        {Patterns=["*.png","*.jpg","*.jpeg"]}]
                });
                if(picked.Count==0){access.Revoke(peer.PairCode);return;}
                using var file=picked.Single();
                await using var stream=await file.OpenReadAsync();
                if(!stream.CanSeek || stream.Length is <=0 or >8388608)throw new SceneTrove.Kernel.ReadFailure("invalid_input");
                reference=new byte[(int)stream.Length];
                await stream.ReadExactlyAsync(reference);
            }
            string? ticket=null;
            if(move.IsChecked==true)
            {
                ticket=await ConfirmMoveAsync(peer.PairCode);
                if(ticket==null){access.Revoke(peer.PairCode);return;}
            }
            string? project=null;
            if(location.IsChecked==true || original.IsChecked==true)
            {
                project=await ConfirmOriginalAsync(peer.PairCode,location.IsChecked==true);
                if(project==null){access.Revoke(peer.PairCode);return;}
            }
            else if(projects.IsChecked==true)
            {
                project=await ProjectDialogs.OpenAsync(owner,shell,peer.PairCode);
                if(project==null){access.Revoke(peer.PairCode);return;}
            }
            string? sheet=null;
            if(sheets.IsChecked==true || vocabulary.IsChecked==true || diagnostics.IsChecked==true || quality.IsChecked==true)
            {
                sheet=quality.IsChecked==true?await QualityDialogs.BatchAsync(owner,shell,peer.PairCode):
                    diagnostics.IsChecked==true?await StudioWindow.DiagnosticsAsync(owner,shell,peer.PairCode):
                    vocabulary.IsChecked==true?await TermDialogs.OpenAsync(owner,shell,peer.PairCode):
                    await SheetDialogs.OpenAsync(owner,shell,peer.PairCode);
                if(sheet==null){access.Revoke(peer.PairCode);return;}
            }
            var grants=(read.IsChecked==true?StudioGrant.Read:0) | (modify.IsChecked==true?StudioGrant.Edit:0) |
                (render.IsChecked==true?StudioGrant.Render:0) | (admin.IsChecked==true?StudioGrant.Manage:0) | (navigate.IsChecked==true?StudioGrant.Navigate:0);
            bool automatic=auto.IsChecked==true && requests.IsChecked==true;
            if(access is IClientApproval managed)
                await managed.GrantOperationsAsync(peer.PairCode,status.Snapshot,Chosen(),
                    new(images.IsChecked==true,edit.IsChecked==true,check.IsChecked==true,
                        previous.SelectedIndex>0?null:client.Text,previous.SelectedIndex>0?owners[previous.SelectedIndex-1].Id:null,backup.IsChecked==true,links.IsChecked==true,basket.IsChecked==true,collections.IsChecked==true,ticket,products.IsChecked==true,sheet,project,deep.IsChecked==true,jobs.IsChecked==true,reference,extra,
                        requests.IsChecked==true ? MakeReview(Chosen(),automatic) : null,
                        grants==0?null:new StudioBusiness(owner,shell).Bind(grants),automatic),default);
            else await access.GrantAsync(peer.PairCode,status.Snapshot,Chosen(),images.IsChecked == true,default);
        }
        else access.Revoke(peer.PairCode);
    }
}
