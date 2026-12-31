using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class RelationWindow
{
    private static string Problem(string code) => code switch
    {
        "not_available" or "offline" => Say("来源已离线或当前无权访问。恢复链接后刷新。", "Source offline or unavailable. Check access and refresh."),
        "stale_snapshot" or "source_changed" or "workspace_changed" => Say("文件、授权或目录已改变。请刷新并重新预览。", "Files or permissions changed. Refresh and preview again."),
        "operation_mismatch" or "already_linked" => Say("这项关联已发生变化。请刷新后再检查。", "This link changed. Refresh the view."),
        "group_conflict" => Say("两个物件已在不同分组中。请先解除原关联。", "These assets belong to separate groups. Detach one first."),
        "ambiguous" => Say("同名候选不止一个，请逐项选择。", "Several candidates share a name. Choose a file for each link."),
        "confirm_candidate" => Say("请为每个缺失引用选择文件。", "Choose a replacement for each missing link."),
        "missing" => Say("未找到同名或内容相符的候选。请先链接包含配套文件的目录。", "No matching file found. Link the folder with the missing files."),
        "copy_not_approved" => Say("仍有文件未确认制作许可。请核对来源与许可。", "Check the processing rights for all required files."),
        "candidate_mismatch" or "unused_choice" => Say("候选的格式、内容或授权不符，请重新选择。", "Review the selected file type, content and rights."),
        "host_required" => Say("UE 包内部引用需要在引擎中处理。此处仅供核对。", "UE package references require the engine. This is a read-only view."),
        "advice_only" => Say("仅支持 OBJ 与 glTF 的外链修复。当前格式可在依赖图中核对。", "Repair copies support OBJ and glTF. Inspect other formats in the graph."),
        "interrupted" => Say("中断的副本已保留。重新核对仍未完成时，请重新预览并确认新批次。", "The interrupted copy is retained. If reconciliation is inconclusive, preview and approve a new batch."),
        "repair_conflict" => Say("副本被修改、占用或目标已存在。已保留现场。", "Copy changed, in use or destination occupied. Review the files."),
        "workspace_in_use" => Say("修复工作区与已链接目录重叠。请先核对链接范围。", "The repair area overlaps a linked source. Review your links."),
        "unsafe_file" or "unsafe_path" or "name_conflict" => Say("文件路径不安全或有重名冲突。请核对原文件。", "Unsafe path or filename conflict. Review the originals."),
        "cycle" => Say("存在循环引用。请先核对依赖图。", "A reference loop needs review in the graph."),
        "over_budget" => Say("这组文件超出单次处理范围。请缩小本次范围。", "This operation is too large. Choose a smaller set."),
        "insufficient_space" => Say("工作区空间不足。", "Insufficient space in the workspace."),
        "platform_unverified" => Say("此平台尚未验证安全发布，只能查看计划。", "Safe publication is unavailable on this platform."),
        "no_repair" => Say("未发现需要修复的引用。", "No missing references detected."),
        "unverified" or "unknown_file" or "incomplete" or "unresolved_reference" or "reference_mismatch" or "unsupported_reference" =>
            Say("有引用缺少可靠证据。请核对文件并重新扫描来源。", "Some references could not be verified. Check the files and rescan the source."),
        _ => Say("本次操作未能确认。请刷新并核对副本记录。", "The result could not be confirmed. Refresh and review copy records.")
    };

    private static string Role(string role) => role switch
    {
        "hard" => Say("硬引用", "Hard reference"), "soft" => Say("软引用", "Soft reference"),
        "material" => Say("材质库", "Material library"), "image" => Say("贴图", "Texture"),
        "buffer" => Say("几何数据", "Geometry"), "baseColor" => Say("基础色", "Base color"),
        "normal" => Say("法线", "Normal"), "roughness" => Say("粗糙度", "Roughness"),
        "metallic" => Say("金属度", "Metallic"), "metalRough" => Say("金属与粗糙度", "Metallic & roughness"),
        "height" => Say("高度", "Height"), "opacity" => Say("透明度", "Opacity"),
        "occlusion" => Say("环境遮蔽", "Occlusion"), "specular" => Say("高光", "Specular"),
        "emissive" => Say("自发光", "Emissive"), _ => Say("关联文件", "Related file")
    };

    private static string Evidence(string kind) => kind switch
    {
        "digest" => Say("内容摘要相同", "Matching digest"),
        "digest_conflict" => Say("内容不符", "Content mismatch"),
        "same_pack_name" => Say("同包同名", "Same pack and name"),
        "same_name" => Say("同名候选", "Matching name"),
        "identical" => Say("主文件相同", "Identical primary file"),
        "otherFormat" => Say("同名不同格式", "Same name, different format"),
        "sameName" => Say("同名不同内容", "Same name, different content"),
        "unverifiedName" => Say("同名待核实", "Unverified namesake"),
        "similar" => Say("预览近似", "Similar preview"),
        "manual" => Say("人工关联", "Manual link"),
        "representation" => Say("其他格式表示", "Alternate format"),
        "related" => Say("组内关联，身份待核实", "In this group, identity unconfirmed"),
        "version" => Say("另一版本", "Version"),
        "same" => Say("同一物件", "Same asset"),
        "derived" => Say("衍生件", "Derived asset"),
        "prefer" => Say("设为优先项", "Set preferred"),
        "decline" => Say("忽略建议", "Dismiss suggestion"),
        "detach" => Say("解除关联", "Detach"),
        "undo" => Say("撤销上次关联操作", "Undo last link action"),
        "revision" => Say("历史修订", "Previous revision"),
        _ => Say("待核对", "Review")
    };

    private static string StateLabel(string state) => state switch
    {
        "published" => Say("已生成", "Published"), "held" => Say("已撤回", "Withdrawn"),
        "conflict" => Say("有变更或冲突", "Changed or in conflict"),
        "unchecked" => Say("待核对", "Not rechecked"),
        "interrupted" => Say("操作中断", "Interrupted"),
        "resolved" => Say("已连接", "Resolved"), "missing" => Say("缺失", "Missing"),
        "offline" => Say("离线", "Offline"), "ambiguous" => Say("多项同名", "Ambiguous"),
        _ => Say("待核实", "Unverified")
    };
}
