# 拾景 SceneTrove · Windows x64

**1.1.0-beta.1 · 未签名预发行版**　拾景可以按已连接 UE 工程搜索，按 Alt+B 选中已有资产，也可以从内容浏览器返回资产或资产包。新增本地规则识别资产包、分项授权的 MCP 操作和工程搜索范围。建议解压到新目录并新建测试库，保留正式版和独立备份。

**1.1.0-beta.1 · Unsigned prerelease**  Search a connected UE project, press Alt+B to select saved assets and navigate back to an asset or pack. This beta adds local pack detection rules, granular MCP grants and project-scoped search. Use a fresh directory and test library. Keep the stable build and independent backups.

**全新安装。** 从 Shijing 版本切换时，先完成未决任务、退出并独立备份旧库、原件和工程。安装版可先在 Windows「已安装的应用」卸载旧程序，再安装 SceneTrove。便携版完整解压到新目录。新建资料库，重新链接原件、配置模型并为 MCP 重新授权。旧库、标签、索引、设置和宿主回执不会自动迁入。不要改名套用旧库或覆盖旧工程，回退时使用匹配的旧程序和旧备份。

**Fresh installation.** Coming from Shijing? Finish pending work, exit and back up the catalog, originals and projects separately. You can uninstall the old app in Windows Installed apps before installing SceneTrove. Extract portable builds to a new folder. Create a new library, relink originals, set up models and authorize MCP again. Catalogs, tags, indexes, settings and editor receipts do not transfer automatically. Keep old projects separate. Never rename a library marker to force it open. To roll back, use the matching old app and backup.

把分散在不同文件夹的美术资产放在同一个视图里查找、检查和选用。你可以保留原来的目录，也可以收集一份独立副本。离线浏览、按名查找和取回原件都无需模型或账号。

## 五分钟上手

**运行库条款。** 使用或再分发前，请阅读并同意适用于随附运行文件的 [Microsoft .NET Library License](Notices/DotNet/LICENSE.txt)，并保留[第三方声明](Notices/DotNet/ThirdPartyNotices.txt)。无法接受这些条件时请勿使用或转发相应程序包。其他软件按各自条款使用。

1. **预发行版（未签名）**。Windows 可能显示未知发布者或阻止运行。请从 `sheeepa/SceneTrove` 的 Releases 页面核对版本与 SHA-256。校验值只能比对文件内容，无法证明发布者身份。保持系统防护开启，来源存疑或系统阻止时请停止。 安装、升级、修复及卸载未在干净 Windows 系统实测。建议先用便携版和独立测试库，保留原件与资料库备份。
2. **任选一种运行方式。** 将 `SceneTrovePortable.zip` 完整解压到可写的新目录，保留 `Portable.json`，打开 `App\SceneTrove.Avalonia.exe`。使用安装版时运行 `SceneTroveSetup.exe`，从开始菜单启动。版本仍在评估时优先选便携版。
3. **打开一份小资料库。** 选择空目录创建库。选择「链接目录」查看已有文件，或用「收集文件」在独立位置保存副本。请勿把资料库或唯一原件放进 App。
4. **查找并选材。** 按 Ctrl+F，输入文件名的一部分，按 Enter。打开详情核实尺寸、依赖和来源，选中物件加入选材篮。先用一两件文件试做「导出文件」，在目标位置检查原件。
5. **保护工作。** 换版本之前核实未完成任务和外部写入，保存独立备份。资料库备份不含全部原件。需要搬盘时另外创建完整迁移 ZIP 并核对所选原件与依赖。

[中文指南](Guide.zh.md) · [兼容性和已知问题](Compatibility.md) · [安装与交付自查](Acceptance.md) · [故障和恢复](Recovery.md) · [模型](Notices/Consent.md) · [AI 客户端访问](MCP.md) · [UE 项目插件](UE.md) · [隐私](Privacy.md) · [许可](Notices/LICENSE) · [第三方声明](Notices/Sources.md) · [变更](Changes.md)

## Quick start

Find and inspect art assets across folders. Link files in place or collect separate copies. Local browsing, name search and original retrieval need neither an account nor a model.

**Runtime terms.** Before use or redistribution, read and agree to the applicable [Microsoft .NET Library License](Notices/DotNet/LICENSE.txt) for the included runtime and preserve its [third-party notices](Notices/DotNet/ThirdPartyNotices.txt). If you cannot accept those conditions, do not use or redistribute the package. Other components retain their own terms.

1. **Unsigned release.** Windows may show an unknown publisher or block the app. Check the version and SHA-256 against Releases in `sheeepa/SceneTrove`. A hash checks file contents only. It cannot identify the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file. Installation, upgrade, repair and uninstall have not been exercised on a clean Windows system. Start with the portable ZIP and a separate test library. Keep backups of originals and libraries.
2. **Choose one edition.** Extract the entire `SceneTrovePortable.zip` into a new writable folder. Keep `Portable.json` next to App and open `App\SceneTrove.Avalonia.exe`. For a per-user installation, run `SceneTroveSetup.exe` and use the Start menu. Prefer portable for evaluation.
3. **Create a small library.** Choose a new empty location. Use **Link folder** to leave the originals in place or **Collect files** to copy them separately. Keep unique data outside App.
4. **Pick an asset.** Press Ctrl+F, enter part of a name and press Enter. Check dimensions, dependencies and rights in Details. Add a selection to the basket. Export one or two files first and verify the copies.
5. **Before switching versions**, reconcile outstanding transfers, finish jobs and make an independent backup. Back up source files separately. To move a library, review which originals and dependencies are included in its migration ZIP.

[English guide](Guide.en.md) · [Compatibility and known issues](Compatibility.md) · [Installation checks](Acceptance.md) · [Troubleshooting and recovery](Recovery.md) · [Models](Notices/Consent.md) · [MCP access](MCP.md) · [UE guide](UE.md) · [Privacy](Privacy.md) · [License](Notices/LICENSE) · [Third-party notices](Notices/Sources.md) · [Changes](Changes.md)

## 独立组件 / Separate components

宿主适配器、模型、推理环境均须另行取得并逐项批准。请先核实实际发行清单和宿主版本。没有插件时可导出文件，再在宿主中手动导入。启用本机模型不会自动开启 MCP。

Host adapters, model weights and the inference environment are separate. Check availability and host versions in the actual release. Without an add-on, export files and import them manually in the destination application. Enabling a local model leaves MCP off.
