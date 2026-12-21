global using static Shijing.Client.ClientText;
using System.Globalization;

namespace Shijing.Client;

/// Only program-owned literals are keys. User text, paths, names and model results
/// are arguments. They must never be looked up or rewritten.
internal static class ClientText
{
    public static bool IsEnglish=>(CultureInfo.DefaultThreadCurrentUICulture??CultureInfo.CurrentUICulture).TwoLetterISOLanguageName=="en";
    public static string TextOf(string key)=>IsEnglish?English.GetValueOrDefault(key,key):key;

    static readonly Dictionary<string,string> English=new(StringComparer.Ordinal)
    {
        ["下载未完成，已保留核验通过的部分。"]="Download incomplete. Verified blocks were kept.",
        // Thumbnails
        ["缩略图读取失败。"]="Could not load the thumbnail.",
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
        ["请选择 .sjpack 离线组件包。"]="Choose a local .sjpack file.",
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
        // CoreClient.cs
        ["资料通道或实例不匹配"]="Library or session mismatch",
        ["响应为空"]="Empty response",
        // CoreHost.cs
        ["资料位置已发生变化，请重新选择。"]="The location changed. Please select it again.",
        ["资料不完整，请保留目录并核对备份"]="Library incomplete. Keep the folder and check your backup.",
        ["所选资料身份已改变。"]="The selected library has a different identity.",
        ["所选资料标记已丢失。"]="The library identity file is missing.",
        ["目录已有其他资料，未接管"]="The folder contains other data. It was left intact.",
        ["核心已停止"]="Core has stopped",
        ["核心路径不可用"]="Core path unavailable",
        ["资料位置不可用"]="Library location unavailable",
        ["无法启动本机核心"]="Could not start the local Core",
        ["核心未就绪"]="Core is not ready",
        ["本机核心版本不匹配"]="Local Core version mismatch",
        // Images.cs
        ["缩略图长度异常"]="Unexpected thumbnail size",
        // Installation.cs
        ["此版本未安装完成或已移出。"]="This installation is incomplete or has been removed.",
        ["程序清单无法核对"]="Could not verify the application manifest",
        ["版本号异常"]="Invalid version number",
        ["请选择本机目录。"]="Select a local folder.",
        ["请选择现有的真实目录。"]="Select an existing folder without links.",
        ["同名目录已存在。请选择其他位置，旧版不会被替换。"]="That folder already exists. Choose another location to keep your previous version intact.",
        ["请选择原生资料或备份。"]="Select a native library or backup.",
        ["安装位置位于要复制的资料目录内，请改选其他位置。"]="Select an installation folder outside the source library.",
        ["可用空间不足，请为资料副本留出足够空间。"]="Free up space for a copy of the library.",
        ["程序路径不可用。"]="The application path is unavailable.",
        ["本机维护程序未启动。"]="Could not start the local maintenance process.",
        ["未完成卸载。请关闭使用中的程序，核对文件和安装凭据，保留现有目录。"]="Removal incomplete. Close the app and verify the files and installation receipt. Keep the folder.",
        ["未完成安装。请检查清单、目录权限、旧资料是否已退出或备份凭据是否匹配。"]="Installation incomplete. Check the manifest and folder permissions. Close the previous version or check the backup receipt.",
        ["安装凭据尚未完成，请保留现有目录。"]="The installation receipt is incomplete. Keep the folder.",
        // LibraryHomes.cs
        ["请选择本机磁盘上的实际文件夹。"]="Choose a folder on a local drive.",
        ["资料路径中不能含有链接。"]="Library paths cannot include links.",
        ["资料位置或身份无法核对。"]="Could not verify the library location or identity.",
        ["请选择完整的 LibraryData 目录。"]="Select the complete LibraryData folder.",
        ["资料库不完整，请保留原位置并核对备份。"]="Library incomplete. Keep it in place and check your backups.",
        ["请先选一个已存在的目录。"]="Choose an existing folder.",
        ["请勿在资料库或备份内部创建新库。"]="Select a location outside existing libraries and backups.",
        ["已有 LibraryData。请选择其他位置，或打开本版创建的资料库。"]="LibraryData already exists. Choose another location or open a library created by this version.",
        ["可用空间不足，请为资料和缩略图留出空间。"]="Free up space for the library and thumbnails.",
        ["请打开本版创建的资料库。旧资料请通过安装器复制。"]="Open a library created by this version. Use the installer to copy an older one.",
        ["资料身份已改变，未自动打开。"]="The library identity has changed. Automatic opening was blocked.",
        ["资料库已变化，未保存位置。"]="The library has changed. Location not saved.",
        ["资料标记不一致。"]="Library markers do not match.",
        // Packs.cs
        ["来源发生变化，请刷新资产包。"]="Source changed. Refresh the packs.",
        // Recovery.cs
        ["核心校验失败"]="Core verification failed",
        ["只接受本机资料目录。"]="Only local library folders are supported.",
        ["请核对实际资料目录。"]="Check the original library folder.",
        ["目标必须是首次使用的版本。"]="The destination must be an unused installation.",
        ["可用空间不足。请保留旧版资料。"]="Not enough space. Keep the previous library.",
        ["无法启动恢复核验。"]="Could not start recovery checks.",
        ["无法验证副本。请确认原生旧版已关闭、资料完整，或使用同账户的核验备份。"]="Copy verification failed. Close the old native app and check the source, or select a verified backup from the same account.",
        // Reference.cs
        ["需要一张库内预览或本机图片。"]="Select a library preview or a local image.",
        ["请缩短修改要求。"]="Shorten the image edit request.",
    };
}
