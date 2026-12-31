global using static SceneTrove.Client.ClientText;
using System.Globalization;

namespace SceneTrove.Client;

/// Only program-owned literals are keys. User text, paths, names and model results
/// are arguments. They must never be looked up or rewritten.
internal static class ClientText
{
    public static bool IsEnglish=>(CultureInfo.DefaultThreadCurrentUICulture??CultureInfo.CurrentUICulture).TwoLetterISOLanguageName=="en";
    public static string TextOf(string key)=>IsEnglish?English.GetValueOrDefault(key,key):key;

    static readonly Dictionary<string,string> English=new(StringComparer.Ordinal)
    {
        // ComponentPackage.cs
        ["组件版本或清单不匹配。"]="The component version or manifest does not match.",
        ["组件清单格式错误。"]="Invalid component manifest.",
        ["组件文件名不符合要求。"]="Invalid file name in the component.",
        ["组件缺少文件。"]="The component is missing files.",
        ["组件文件不可用。"]="A component file is unavailable.",
        ["组件清单大小错误。"]="Invalid component manifest size.",
        ["组件清单已变化。"]="The component manifest has changed.",
        ["组件大小与清单不一致。"]="The file size differs from the manifest.",
        ["组件内容损坏，未激活。"]="Damaged component. It has not been activated.",
        ["请选择 .stpack 离线组件包。"]="Choose a local .stpack file.",
        ["组件包大小异常。"]="Unexpected package size.",
        ["组件包没有清单。"]="The package has no manifest.",
        ["组件文件集合与清单不一致。"]="The package contents differ from the manifest.",
        ["可用空间不足，请为新组件和临时文件留出空间。"]="Free up space for the component and its temporary files.",
        ["组件目录已被占用。"]="The component folder is in use.",
        ["组件目录包含未登记文件。"]="The component folder contains unlisted files.",
        ["组件不完整，未激活。"]="Incomplete component. It has not been activated.",
        // ComponentStore.cs
        ["请使用本机磁盘上的完整路径。"]="Select a full path on a local drive.",
        ["请使用实际目录，不能经过链接。"]="Select a folder directly, without links.",
        ["组件登记记录损坏。"]="Damaged component registration.",
        ["组件登记记录格式错误。"]="Invalid component registration.",
        ["请先安装并启用智能检索组件。"]="Install and enable Search first.",
        ["组件位置不可用。"]="The component location is unavailable.",
        ["组件目录被占用。"]="The component folder is busy.",
        ["尚未安装此组件。"]="This component is not installed.",
        ["组件登记已变化，未切换。"]="Registration changed. The active component was left alone.",
    };
}
