using Avalonia.Controls;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class StudioWindow
{
    enum MenuArea { None, Navigation, Files, Copy, Settings, About }
    sealed record Command(string Key,BuiltinId? Owner,Func<Task> Run,Func<string>? Label,
        MenuArea Area,int Order,Func<bool>? Visible);
    readonly Dictionary<string,Command> commands=new(StringComparer.Ordinal);

    static Func<Task> Sync(Action apply)=>()=>{apply();return Task.CompletedTask;};
    void Register(string key,string? route,Func<Task> run,Func<string>? label=null,
        MenuArea area=MenuArea.None,int order=0,Func<bool>? visible=null)
    {
        BuiltinId? owner=route==null?null:BuiltinModules.OwnerOf(route);
        if((label==null)!=(area==MenuArea.None) ||
            !commands.TryAdd(key,new(key,owner,run,label,area,order,visible)))
            throw new InvalidOperationException("Duplicate or incomplete desktop entry "+key);
    }

    void RegisterCommands()
    {
        RegisterSearch();
        RegisterCatalog();
        RegisterSelection();
        RegisterLibrary();
        RegisterDelivery();
        RegisterLocal();
        RegisterModels();
        RegisterPreview();
        RegisterMetadata();
        RegisterRelations();
        RegisterValidation();
    }

    internal IReadOnlyList<string> MenuKeys()=>commands.Values
        .Where(c=>c.Label!=null && (c.Visible?.Invoke()??true)).OrderBy(c=>c.Order)
        .Select(c=>c.Key).ToArray();

    Control[] MenuEntries()
    {
        var entries=new List<Control>();
        MenuItem? copy=null;
        MenuArea previous=MenuArea.None;
        foreach(var key in MenuKeys())
        {
            var command=commands[key];
            var area=command.Area==MenuArea.Copy?MenuArea.Files:command.Area;
            if(previous!=MenuArea.None && area!=previous)entries.Add(new Separator());
            previous=area;
            var item=new MenuItem {Header=command.Label!(),Tag=key};
            item.Click+=ActionClick;
            if(command.Area==MenuArea.Copy)
            {
                if(copy==null)
                {
                    copy=new MenuItem {Header=Say("打开与复制单件信息","Open or copy item details")};
                    entries.Add(copy);
                }
                copy.Items.Add(item);
            }
            else entries.Add(item);
        }
        return entries.ToArray();
    }

    void RegisterSearch()
    {
        Register("all","search_assets",()=>Model.NavigateAsync("all"),
            ()=>Model.L.Gallery,MenuArea.Navigation,10,()=>!Navigation.IsVisible);
        Register("pasteReference","request.paste_reference",()=>FileActions.PasteAsync(),
            ()=>Say("粘贴参考图   Ctrl+Shift+V","Paste reference image   Ctrl+Shift+V"),MenuArea.Files,90,()=>!Model.Gallery.AtPacks);
        Register("search","search_assets",()=>Model.SearchAsync());
        Register("suggestions","search_assets",async ()=>
        {
            await Model.Desk.ToggleSuggestionsAsync(); Model.Refresh();
        });
        Register("attributes","search_assets",()=>ChooseAttributesAsync());
        Register("conditions","filter",()=>collections.BuildAsync(),
            ()=>Model.L.Conditions,MenuArea.Files,120);
        Register("similar","search_assets",()=>library.PictureAsync(true));
        Register("picture","search_assets",()=>library.PictureAsync(false));
    }

    void RegisterCatalog()
    {
        Register("packs","list_packs",()=>Model.NavigateAsync("packs"),
            ()=>Model.L.Packs,MenuArea.Navigation,20,()=>!Navigation.IsVisible);
        Register("files","files",()=>Model.NavigateAsync("files"),
            ()=>Model.L.Files,MenuArea.Files,110);
        Register("manage","request.automatic",()=>library.PacksAsync(),
            ()=>Model.L.Group,MenuArea.Files,320);
    }

    void RegisterSelection()
    {
        Register("favorites","favorites",()=>Model.NavigateAsync("favorites"),
            ()=>Model.L.Favorite,MenuArea.Navigation,30,()=>!Navigation.IsVisible);
        Register("basket","selection_basket",()=>Model.NavigateAsync("basket"));
        Register("favorite","request.favorite",()=>Model.Selection.StarAsync());
        Register("add","selection_basket",()=>Model.Selection.BasketAsync());
        Register("save","selection_basket",()=>selection.EditAsync(null));
        Register("scenes","scenes",()=>selection.PlansAsync(),
            ()=>Model.L.Plans,MenuArea.Navigation,40,()=>!Navigation.IsVisible);
        Register("notes","notes",()=>selection.NotesAsync());
        Register("undo","undo",()=>Model.Desk.UndoAsync());
        Register("collections","collections",()=>collections.OpenAsync(),
            ()=>Model.L.Collections,MenuArea.Files,130,()=>!Navigation.IsVisible);
    }

    void RegisterLibrary()
    {
        Register("link","request.link",()=>library.LinkAsync(),
            ()=>Model.L.Link,MenuArea.Files,70);
        Register("tasks","tasks",()=>library.TasksAsync(),
            ()=>Model.L.Task,MenuArea.Files,330);
        Register("backup","backup_library",()=>library.BackupAsync(),
            ()=>Model.L.Backup,MenuArea.Files,350);
        Register("exchange","create_migration_zip",()=>ExchangeDialogs.RunAsync(this,Model),
            ()=>Say("跨库查找与归档","Libraries and archives"),MenuArea.Files,360);
        Register("pause","pause_scan",Sync(()=>{Model.Desk.PauseScan();}));
        Register("cancelTask","cancel_task",Sync(()=>{Model.Tasks.Cancel();}));
        Register("language","language",Sync(()=>
        {
            Language.Set(!Model.English);
            Model.Relabel();
            DataContext = null;
            DataContext = Model;
            ArrangeGallery();
            if (!saveLanguage(Model.English))
                Model.Inform(Say("语言设置仅本次有效。", "Language changed for this session only."));
        }),
            ()=>Model.L.Language,MenuArea.About,430);
        Register("version","version",()=>VersionAsync(),
            ()=>Say("版本与恢复","Version and recovery"),MenuArea.About,420,()=>Model.Sheets!=null);
    }

    void RegisterDelivery()
    {
        Register("ueLocate","ue_locate",()=>LocateInEditorAsync(),
            ()=>Say("在 UE 内容浏览器中定位   Alt+B","Locate in UE Content Browser   Alt+B"),
            MenuArea.Files,155,()=>Model.AnySelection && editorList.Length>0);
        Register("collect","request.collect_files",()=>Transfers.ChooseAsync(false),
            ()=>Model.L.Collect,MenuArea.Files,50);
        Register("collectFolder","request.collect_folder",()=>Transfers.ChooseAsync(true),
            ()=>Model.L.CollectFolder,MenuArea.Files,60);
        Register("locate","request.locate",()=>Transfers.OfferAsync(true),
            ()=>Model.L.Locate,MenuArea.Files,160,()=>Model.AnySelection);
        Register("copyFiles","request.copy_file",()=>Transfers.OfferAsync(false),
            ()=>Model.L.CopyFiles,MenuArea.Files,170,()=>Model.AnySelection);
        Register("exportFiles","host_exchange",()=>Transfers.ExportAsync(),
            ()=>Model.L.Export,MenuArea.Files,150,()=>Model.AnySelection);
        Register("openAsset","request.open_asset",()=>FileActions.OpenAsync(false),
            ()=>Say("用默认应用打开…","Open in default application…"),MenuArea.Copy,180,()=>Model.AnySelection);
        Register("openWith","request.open_with",()=>FileActions.OpenAsync(true),
            ()=>Say("选择打开方式…","Open with…"),MenuArea.Copy,190,()=>Model.AnySelection);
        Register("copyName","request.copy_name",()=>FileActions.CopyAsync("copyName"),
            ()=>Say("原名","Original name"),MenuArea.Copy,200,()=>Model.AnySelection);
        Register("copyPath","request.copy_path",()=>FileActions.CopyAsync("copyPath"),
            ()=>Say("本机路径","Local path"),MenuArea.Copy,210,()=>Model.AnySelection);
        Register("copyPreview","request.copy_preview",()=>FileActions.CopyAsync("copyPreview"),
            ()=>Say("预览图","Preview"),MenuArea.Copy,220,()=>Model.AnySelection);
        Register("copyTechnical","request.copy_technical",()=>FileActions.CopyAsync("copyTechnical"),
            ()=>Say("技术信息 · JSON","Technical data · JSON"),MenuArea.Copy,230,()=>Model.AnySelection);
        Register("fileHistory","history",()=>Transfers.HistoryAsync(),
            ()=>Model.L.TransferHistory,MenuArea.Files,80);
        Register("projectHistory","project_history",()=>ProjectDialogs.HistoryAsync(this,Model),
            ()=>Say("模拟交付记录","Simulation history"),MenuArea.Files,100,()=>Model.Projects!=null);
        Register("project","host_exchange",()=>ProjectDialogs.OpenAsync(this,Model),
            ()=>Say("工程交付与使用记录","Project delivery and history"),MenuArea.Files,140,()=>Model.AnySelection && Model.Projects!=null);
    }

    void RegisterLocal()
    {
        Register("tray",null,Sync(()=>{ToTray();}),
            ()=>Say("收起到托盘","Hide in tray"),MenuArea.Files,340);
        Register("refresh",null,()=>library.RefreshAsync());
        Register("restore-quick",null,async ()=>
        {
            await Model.Desk.RestoreQuickAsync(); Model.Refresh();
        });
        Register("cancel",null,Sync(()=>{Model.CancelSearch();}));
        Register("back",null,()=>Model.Gallery.HistoryAsync(true));
        Register("forward",null,()=>Model.Gallery.HistoryAsync(false));
        Register("reset",null,async ()=>
        {
            Model.Gallery.Defaults(); await Model.SearchAsync();
        });
        Register("filter",null,Sync(()=>{Model.EditingFilters = !Model.EditingFilters;}));
        Register("multi",null,Sync(()=>{Model.Gallery.Multi = !Model.Gallery.Multi;}));
        Register("deselect",null,Sync(()=>{Model.Desk.ClearSelection(); Model.CloseInspector();}));
        Register("close",null,Sync(()=>{Model.CloseInspector(); Wall.Focus();}));
        Register("access",null,()=>access.ShowAsync(),
            ()=>Model.L.Access,MenuArea.Settings,380);
        Register("help",null,async ()=>
        {
            await Dialogs.AskAsync(this, Model.L.Help, Say(
                "链接总目录后，拾景会发现资产包并建立预览。单击选择，双击显示详情，按住 Ctrl 加选，Shift 连选。\n\nCtrl+F  查找      Ctrl+B  选材篮      Ctrl+Z  撤回\nEnter  详情      Esc  返回      F5  刷新",
                "Link a parent folder to discover packs. Click to select, double-click for details. Ctrl adds to selection and Shift selects a range.\n\nCtrl+F  Search     Ctrl+B  Basket     Ctrl+Z  Undo\nEnter  Details     Esc  Back     F5  Refresh"));
        },
            ()=>Model.L.Help,MenuArea.About,440);
        Register("dismiss",null,Sync(()=>{Model.Inform("");}));
    }

    void RegisterModels()
    {
        Register("pauseIndex","model_jobs",async ()=>
        {
            if(Model.Jobs!=null)
            {
                await Model.Jobs.PauseAsync(default);
            }
        });
        Register("cancelIndex","model_jobs",async ()=>
        {
            if(Model.Jobs!=null)
            {
                await Model.Jobs.CancelAsync(default);
            }
        });
        Register("models","models",()=>models.OpenAsync(),
            ()=>Model.L.Models,MenuArea.Settings,370);
        Register("analyze","analyze",()=>organization.AnalyzeAsync(),
            ()=>Model.L.Analyze,MenuArea.Files,300,()=>Model.AnySelection);
    }

    void RegisterPreview()
    {
        Register("inspect","get_asset",()=>InspectAsync());
        Register("compare","compare",async ()=>
        {
            await selection.CompareAsync(); Wall.Focus();
        });
        Register("evidence","get_asset",()=>EvidenceDialogs.ReviewAsync(this,Model),
            ()=>Model.L.Evidence,MenuArea.Files,280,()=>Model.AnySelection);
        Register("viewer","render_mesh",async ()=>
        {
            if(Model.Viewer!=null && Model.Desk.Detail?.Item is {} item)
            {
                var viewer=new ViewerWindow(Model.Viewer,new(Model.LibraryId,item.AssetId,item.Rev),item.Name,
                    ct=>Model.Desk.ThumbnailAsync(item,ct));
                await viewer.ShowDialog(this);
                if(viewer.CoverChanged)
                {
                    await Model.RefreshCoverAsync(Pictures.Clear);
                    if(Model.Inspecting) await Model.Desk.ShowAsync(item.AssetId);
                }
            }
        });
        Register("channels","render_texture",async ()=>
        {
            if(Model.Textures!=null && Model.Desk.Detail?.Item is {} picture)
            {
                await new TextureWindow(Model.Textures,new(Model.LibraryId,picture.AssetId,picture.Rev),picture.Name).ShowDialog(this);
            }
        });
    }

    void RegisterMetadata()
    {
        Register("vocabulary","exchange_metadata",()=>TermDialogs.OpenAsync(this,Model),
            ()=>Say("分类与标签词表","Categories and tags"),MenuArea.Files,250,()=>Model.AnySelection && Model.Sheets!=null);
        Register("sheets","exchange_metadata",()=>SheetDialogs.OpenAsync(this,Model),
            ()=>Say("整理资料交换 · CSV / JSON","Metadata exchange · CSV / JSON"),MenuArea.Files,260,()=>Model.AnySelection && Model.Sheets!=null);
        Register("products","organize_pack",()=>ProductDialogs.OpenAsync(this,Model),
            ()=>Say("主包与公共资料","Product packs"),MenuArea.Files,270,()=>Model.AnySelection && Model.Products!=null);
        Register("organize","organize_asset",()=>organization.EditAsync(),
            ()=>Model.L.Organize,MenuArea.Files,240,()=>Model.AnySelection);
        Register("undoMetadata","undo_patch",()=>organization.UndoAsync(),
            ()=>Say("撤回上次整理","Undo organization edit"),MenuArea.Files,310);
        Register("rights","request.rights",async ()=>
        {
            if(Model.Rights is {} rights)
            {
                await RightsDialogs.EditAsync(this,rights,await Model.SelectedReferencesAsync());
            }
        },
            ()=>Model.L.Rights,MenuArea.Files,290,()=>Model.AnySelection);
        Register("batchChecks","exchange_metadata",()=>QualityDialogs.BatchAsync(this,Model),
            ()=>Say("批量检查与导出","Batch checks and export"),MenuArea.Settings,410,()=>Model.Sheets!=null);
    }

    void RegisterRelations()
    {
        Register("relations","link_assets",async ()=>
        {
            if(Model.Relations!=null && Model.Rights!=null && Model.Desk.Detail?.Item is {} focus)
            {
                await new RelationWindow(Model.Relations, Model.Rights,new(Model.LibraryId,focus.AssetId,focus.Rev)).ShowDialog(this);
            }
        });
    }

    void RegisterValidation()
    {
        Register("rules","create_preset",()=>QualityDialogs.ManageAsync(this,Model),
            ()=>Say("自定义检查","Custom checks"),MenuArea.Settings,400,()=>Model.Sheets!=null);
        Register("presets","preset_state",()=>library.PresetsAsync(),
            ()=>Model.L.Inspect,MenuArea.Settings,390);
        Register("validate","validate",()=>library.ValidateAsync());
    }
}
