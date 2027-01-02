using System.Collections.Frozen;
using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

// The module is the unit of registration. Ownership, scope and write intent are determined
// by compiled declarations. Per-library state and handler instances never live here.
public sealed class BuiltinModule
{
    public BuiltinId Id {get;}
    public BusinessArea Area {get;}
    public IReadOnlyList<StudioAction> Operations {get;}
    public IReadOnlyList<WorkspaceAction> Requests {get;}
    public IReadOnlyList<string> Tools {get;}
    internal BuiltinModule(BuiltinId id,BusinessArea area,StudioAction[] operations,WorkspaceAction[] requests,string[] tools)
    {
        Id=id;
        Area=area;
        Operations=Array.AsReadOnly(operations.Select(action=>action with {Owner=id}).ToArray());
        Requests=Array.AsReadOnly(requests.Select(action=>action with {Owner=id}).ToArray());
        Tools=Array.AsReadOnly(tools.ToArray());
    }
}

public static class BuiltinModules
{
    const StudioGrant R=StudioGrant.Read,E=StudioGrant.Edit,V=StudioGrant.Render,M=StudioGrant.Manage,N=StudioGrant.Navigate;
    public static IReadOnlyList<BuiltinModule> All {get;}=Array.AsReadOnly<BuiltinModule>(
    [
        new(BuiltinId.Library,BusinessArea.Library,
        [
            new("version",R),
            new("verify_install",M,Session:true),
            new("health",M,Session:true),
            new("storage",M,Session:true),
            new("tasks",M,Session:true),
            new("backups",M,Session:true),
            new("background",M,0,0,"enabled",true,Session:true),
            new("scan_pace",M,0,0,"value",true,Session:true),
            new("language",M,0,0,"name",true,Session:true),
            new("pause_scan",M,Write:true,Session:true),
            new("cancel_task",M,Write:true,Session:true),
        ],
        [
            new("library_create",WorkspaceTarget.Library,"创建独立资料库","Create a separate library"),
            new("library_open",WorkspaceTarget.Library,"打开其他资料库","Open another library"),
            new("library_restore",WorkspaceTarget.Library,"迁移与恢复到新位置","Migrate or restore separately"),
            new("reconnect",WorkspaceTarget.Library,"重新核准断开的来源","Reconnect an approved source"),
            new("backup_to",WorkspaceTarget.Library,"选择独立备份位置","Choose backup destination"),
            new("retention",WorkspaceTarget.Library,"修改自动备份保留数量","Change daily backup retention",Named:true),
            new("cancel_scan",WorkspaceTarget.Source,"放弃扫描检查点","Discard scan checkpoint"),
            new("link",WorkspaceTarget.Library,"选择并链接新来源","Choose and link a new source"),
            new("scan",WorkspaceTarget.Source,"扫描或继续扫描来源","Scan or resume this source",Routine:true),
            new("unlink",WorkspaceTarget.Source,"解除来源链接","Unlink this source"),
            new("watch",WorkspaceTarget.Source,"自动检查来源变更","Watch for changes",Routine:true),
            new("manual",WorkspaceTarget.Source,"停止自动检查","Stop watching",Routine:true),
        ],["library_status", "backup_library", "create_migration_zip"]),
        new(BuiltinId.Catalog,BusinessArea.Assets,
        [
            new("files",R,0,0,"text offset",Session:true),
        ],
        [
            new("single",WorkspaceTarget.Source,"将来源合为一个包","Group into one pack"),
            new("automatic",WorkspaceTarget.Source,"恢复智能分包","Restore automatic packs"),
            new("undo",WorkspaceTarget.Source,"撤回上次分包设置","Undo the previous boundary change"),
            new("merge",WorkspaceTarget.Pair,"合入其他包","Merge into another pack",Routine:true),
            new("split",WorkspaceTarget.Asset,"拆为独立包","Split into a pack",Routine:true),
            new("rename",WorkspaceTarget.Pack,"更改包显示名","Rename pack",Routine:true,Named:true),
            new("exclude",WorkspaceTarget.Pack,"排除子目录","Exclude subfolder"),
            new("restore",WorkspaceTarget.Source,"恢复已排除目录","Restore excluded folder"),
            new("show",WorkspaceTarget.Source,"显示资产包","Show pack"),
            new("pause",WorkspaceTarget.Pack,"暂停包的更新","Pause pack updates",Routine:true),
            new("resume",WorkspaceTarget.Pack,"继续包的更新","Resume pack updates",Routine:true),
            new("hide",WorkspaceTarget.Pack,"收起资产包","Hide pack"),
            new("pin_cover",WorkspaceTarget.Asset,"固定包封面","Pin pack cover",Routine:true),
            new("auto_cover",WorkspaceTarget.Pack,"恢复自动封面","Restore automatic cover",Routine:true),
        ],["list_packs"]),
        new(BuiltinId.Metadata,BusinessArea.Assets,
        [
            new("metadata",R,1,24),
            new("rights",R,1,24),
            new("patch",E,1,24,"patch",true),
            new("preview_patch",E,1,24,"patch"),
            new("undo_patch",E,1,24,"id",true),
            new("suggestion",E,1,1,"id enabled",true),
            new("vocabulary",M,0,0,"offset"),
        ],
        [
            new("rights",WorkspaceTarget.Asset,"核实来源和许可","Verify source and license"),
        ],["organize_asset", "organize_pack", "exchange_metadata"]),
        new(BuiltinId.Relations,BusinessArea.Assets,
        [
            new("repair_history",M,0,0,"offset"),
            new("graph",M,1,1,"offset"),
            new("versions",M,1,1,"offset"),
            new("replacement",M,2,2),
            new("peers",M,1,1,"text offset"),
        ],
        [
            new("repair",WorkspaceTarget.Asset,"创建独立修复副本","Create a repair copy"),
            new("repair_recycle",WorkspaceTarget.Asset,"回收修复副本","Recycle a repair copy"),
            new("repair_restore",WorkspaceTarget.Asset,"恢复修复副本","Restore a repair copy"),
        ],["link_assets"]),
        new(BuiltinId.Search,BusinessArea.Discovery,
        [
            new("filter",R,1,24,"filter"),
        ],
        [
            new("paste_reference",WorkspaceTarget.Library,"粘贴参考图到本机查找","Paste a search image locally"),
        ],["search_assets"]),
        new(BuiltinId.Selection,BusinessArea.Discovery,
        [
            new("favorites",R,0,0,"offset",Session:true),
            new("scenes",R,0,0,"offset",Session:true),
            new("scene",R,0,0,"id offset",Session:true),
            new("collections",R,0,0,"offset"),
            new("collection",R,0,0,"id offset"),
            new("undo",E,1,24,"id",true,Session:true),
            new("edit_scene",E,1,24,"id name text choices notes",true,Session:true),
            new("favorite",E,1,24,"enabled",true,Session:true),
            new("notes",E,1,24,"text form",true,Session:true),
            new("save_scene",E,1,24,"name text choices notes",true,Session:true),
            new("save_collection",E,0,0,"name filter",true),
            new("delete_collection",E,0,0,"id",true),
        ],
        [
            new("favorite",WorkspaceTarget.Asset,"添加到收藏","Add to favorites",Routine:true),
            new("unfavorite",WorkspaceTarget.Asset,"取消收藏","Remove from favorites",Routine:true),
        ],["selection_basket"]),
        new(BuiltinId.Models,BusinessArea.Discovery,
        [
            new("models",M),
            new("index_policy",M,0,0,"id enabled captions",true),
            new("index_control",M,0,0,"name",true),
            new("release_models",M,Write:true),
            new("analyze",M,1,24,"",true,true),
        ],
        [
            new("editor_search",WorkspaceTarget.Library,"核对编辑器并行查找权限","Review CPU search alongside an editor"),
            new("model_folder",WorkspaceTarget.Library,"选择已核验的模型目录","Choose an existing model folder"),
            new("model_import",WorkspaceTarget.Library,"选择离线模型组件","Choose an offline model component"),
            new("model_enable",WorkspaceTarget.Library,"启用模型组件","Enable model component",Named:true),
            new("model_disable",WorkspaceTarget.Library,"停用模型组件","Disable model component",Named:true),
            new("model_rollback",WorkspaceTarget.Library,"回退索引","Roll back index"),
        ],["model_jobs"]),
        new(BuiltinId.Preview,BusinessArea.Inspection,
        [
            new("compare",R,2,24,Session:true),
            new("mesh_info",V,1,1,Inputs:true),
            new("texture_info",V,1,1,Inputs:true),
            new("render_mesh",V,1,1,"camera",Inputs:true),
            new("render_texture",V,1,1,"texture",Inputs:true),
            new("sample_texture",V,1,1,"texture u v",Inputs:true),
            new("set_cover",E,1,1,"camera",true,true),
            new("reset_cover",E,1,1,"",true,true),
            new("cache_limit",M,0,0,"value",true,Session:true),
            new("release_previews",M,Write:true,Session:true),
        ],
        [
        ],["get_preview", "get_asset"]),
        new(BuiltinId.Validation,BusinessArea.Inspection,
        [
            new("presets",R,0,0,"offset",Session:true),
            new("validate",R,1,24,"id",Inputs:true,Session:true),
            new("create_preset",M,0,0,"name rules",true,Session:true),
            new("preset_state",M,0,0,"name id",true,Session:true),
        ],
        [
            new("preset_import",WorkspaceTarget.Library,"导入检查预设","Import check preset"),
            new("preset_remove",WorkspaceTarget.Library,"移除检查预设","Remove check preset",Named:true),
        ],[]),
        new(BuiltinId.Delivery,BusinessArea.Delivery,
        [
            new("ue_projects",N),
            new("ue_locate",N,1,24,"id",true),
            new("ue_show",N,1,1,"id",true),
            new("ue_pack",N,1,1,"id",true),
            new("project_history",M,0,0,"id offset"),
            new("history",M,0,0,"offset"),
            new("projects",M),
        ],
        [
            new("restore_archive",WorkspaceTarget.Library,"恢复资产归档到新目录","Restore an archive to a new folder"),
            new("archive",WorkspaceTarget.Asset,"归档原件与依赖","Archive an asset and its dependencies"),
            new("project_reconcile",WorkspaceTarget.Library,"按原操作号对账","Reconcile a project operation"),
            new("project_return",WorkspaceTarget.Library,"核对工程回库清单","Review a project return"),
            new("project_undo",WorkspaceTarget.Library,"撤回演练","Undo simulation"),
            new("reconcile",WorkspaceTarget.Library,"核对文件交付记录","Reconcile a file operation"),
            new("collect_files",WorkspaceTarget.Library,"选择文件并收集","Collect selected files"),
            new("collect_folder",WorkspaceTarget.Library,"选择目录并收集","Collect selected folders"),
            new("copy_name",WorkspaceTarget.Asset,"复制名称到剪贴板","Copy name to clipboard"),
            new("copy_path",WorkspaceTarget.Asset,"复制本机路径到剪贴板","Copy local path to clipboard"),
            new("copy_technical",WorkspaceTarget.Asset,"复制技术信息到剪贴板","Copy technical data to clipboard"),
            new("copy_preview",WorkspaceTarget.Asset,"复制预览到剪贴板","Copy preview to clipboard"),
            new("copy_file",WorkspaceTarget.Asset,"复制原件到剪贴板","Copy file to clipboard"),
            new("locate",WorkspaceTarget.Asset,"打开原件所在文件夹","Reveal original in folder"),
            new("open_asset",WorkspaceTarget.Asset,"用默认程序打开原件","Open original with default app"),
            new("open_with",WorkspaceTarget.Asset,"选择打开方式","Open original with"),
        ],["read_approved_file", "check_export", "review_delivery", "simulate_delivery", "host_exchange"]),
    ]);

    static readonly FrozenDictionary<BuiltinId,BuiltinModule> Modules=All.ToFrozenDictionary(m=>m.Id);
    internal static readonly IReadOnlyList<StudioAction> Operations=Array.AsReadOnly(All.SelectMany(m=>m.Operations).ToArray());
    internal static readonly IReadOnlyList<WorkspaceAction> Requests=Array.AsReadOnly(All.SelectMany(m=>m.Requests).ToArray());
    internal static readonly FrozenDictionary<string,StudioAction> Actions=Operations.ToFrozenDictionary(x=>x.Key,StringComparer.Ordinal);
    internal static readonly FrozenDictionary<string,WorkspaceAction> OwnerActions=Requests.ToFrozenDictionary(x=>x.Key,StringComparer.Ordinal);
    public static readonly FrozenDictionary<string,BuiltinId> Legacy=All.SelectMany(m=>m.Tools.Select(t=>(t,m.Id)))
        .ToFrozenDictionary(p=>p.t,p=>p.Id,StringComparer.Ordinal);
    public static BuiltinModule Get(BuiltinId id)=>Modules[id];

    // Desktop references are validated locally. They never provide remote execution authority.
    public static BuiltinId OwnerOf(string route)
    {
        if(route.StartsWith("request.",StringComparison.Ordinal))
            return WorkspaceAction.Find(route[8..]).Owner;
        if(Actions.TryGetValue(route,out var action))return action.Owner;
        return Legacy.TryGetValue(route,out var module)?module:throw new InvalidOperationException("Unknown route "+route);
    }

    static BuiltinModules()
    {
        if(Modules.Count!=Enum.GetValues<BuiltinId>().Length ||
            Operations.Count!=Actions.Count || Requests.Count!=OwnerActions.Count ||
            Legacy.Count!=All.Sum(m=>m.Tools.Count))throw new InvalidOperationException("Duplicate or unregistered module entry");
        foreach(var action in Operations)action.Validate();
        if(Requests.Any(r=>r.Key is "grant" or "approve" or "access" || r.Routine && r.Target==WorkspaceTarget.Library ||
            string.IsNullOrWhiteSpace(r.Chinese) || string.IsNullOrWhiteSpace(r.English)))
            throw new InvalidOperationException("Invalid owner action");
    }
}
