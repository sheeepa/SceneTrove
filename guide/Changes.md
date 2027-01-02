1.1.0-beta.1

# 拾景 SceneTrove · 1.1.0-beta.1

**1.1.0-beta.1 · 未签名预发行版**　拾景可以按已连接 UE 工程搜索，按 Alt+B 选中已有资产，也可以从内容浏览器返回资产或资产包。新增本地规则识别资产包、分项授权的 MCP 操作和工程搜索范围。建议解压到新目录并新建测试库，保留正式版和独立备份。

**1.1.0-beta.1 · Unsigned prerelease**  Search a connected UE project, press Alt+B to select saved assets and navigate back to an asset or pack. This beta adds local pack detection rules, granular MCP grants and project-scoped search. Use a fresh directory and test library. Keep the stable build and independent backups.

## 在拾景搜工程，在 UE 选中资产

1. 在单独的测试工程中启用本版 SceneTroveBridge。GitHub 提供 UE 5.9.0 Win64 插件源码，需自行编译。先备份，不要覆盖已有插件。
2. 在拾景中新建测试资料库，链接工程目录或 Content 目录并完成扫描。名称搜索无需模型。语义检索需要兼容的本地模型和索引，深搜由用户主动触发。
3. 在 UE 控制台运行 `SceneTrove.Connect`，选择工程外的独立交换目录并确认。在拾景底部 UE 菜单选择「连接 UE 交换目录…」，选同一目录。连接不会自动授权新来源。
4. 从 UE 菜单选择工程。多个工程同名时核对会话短码。搜索范围只包含已链接、已扫描的可用资产，没有命中时范围保持不变。选「全部已链接来源」可退出工程范围。
5. 选择同一工程的 1–24 个已保存资产，点击「→ UE」或按 Alt+B。在内容浏览器核对选中结果。此操作不重新导入，也不保存工程。支持工程 Content 及已挂载的工程插件 Content 中的 .uasset 和 .umap。仅有磁盘文件但尚未在 UE 注册的对象、重定向器及身份不明确的包不能定位。
6. 在 UE 内容浏览器中右键单个资产，选择「在拾景中定位」或「在拾景查看所属资产包」。文件被改名、移动或替换后请刷新扫描。断开用 `SceneTrove.Disconnect`，拾景端可停止工程定位。

**验证范围**　UE 5.9 隔离测试工程已验证插件加载、资产注册和选中回读。自动化联调用测试插件和进程间报文中继。普通桌面原版直连、菜单点击、窗口焦点及两个同时可见的编辑器仍需交互验证。

## Search in SceneTrove and select in Unreal Editor

1. Build the UE 5.9.0 Win64 SceneTroveBridge source and enable it in a separate test project. Back up first. Keep existing plug-ins intact.
2. Create a test library, link the project or its Content directory, then scan it. Name search works without models. Semantic search needs a compatible local index. Start deep search explicitly.
3. Run `SceneTrove.Connect` in the editor console and approve a private exchange folder outside the project. Choose that same folder under UE → Connect UE exchange folder in SceneTrove. Connecting grants no new source access.
4. Choose a project in the UE menu. Use the short session identifier for duplicate names. Only scanned, available assets from linked sources are eligible. Empty results stay in scope. Choose All linked sources to reset.
5. Select 1–24 saved assets from one project and click → UE or press Alt+B. Check the selection in the Content Browser. Navigation imports nothing and does not save the project. Supported files include .uasset and .umap in project Content or mounted project plug-in Content. Unregistered files, redirectors and ambiguous packages cannot be selected.
6. Right-click one asset in the Content Browser and choose Show in SceneTrove or Show pack in SceneTrove. Rescan after renaming, moving or replacing files. End the session with `SceneTrove.Disconnect` or stop navigation in SceneTrove.

**Test coverage**  Isolated UE 5.9 projects verified plug-in loading, asset registration and selection readback. Automated integration used a test module and a message relay. Direct interaction between unmodified apps, menu clicks, window focus and two visible editors still need interactive verification.

## 1.0.0 · 历史版本 / Previous version

**拾景 SceneTrove · Windows 1.0.0 正式版**
**全新安装。** 从 Shijing 版本切换时，先完成未决任务、退出并独立备份旧库、原件和工程。安装版可先在 Windows「已安装的应用」卸载旧程序，再安装 SceneTrove。便携版完整解压到新目录。新建资料库，重新链接原件、配置模型并为 MCP 重新授权。旧库、标签、索引、设置和宿主回执不会自动迁入。不要改名套用旧库或覆盖旧工程，回退时使用匹配的旧程序和旧备份。

**SceneTrove · Windows 1.0.0 release**
**Fresh installation.** Coming from Shijing? Finish pending work, exit and back up the catalog, originals and projects separately. You can uninstall the old app in Windows Installed apps before installing SceneTrove. Extract portable builds to a new folder. Create a new library, relink originals, set up models and authorize MCP again. Catalogs, tags, indexes, settings and editor receipts do not transfer automatically. Keep old projects separate. Never rename a library marker to force it open. To roll back, use the matching old app and backup.

## 面向首次使用者

- 将分散的目录链接到本机资料库，或收集一份独立副本。任意操作前可核对重复位置、来源和相关文件。
- 按原名、展示名和已确认资料查找。可以用明确的尺寸、格式与主色筛选，未知值单独处理。离线来源不等于文件已经删除。
- 用图片和静态模型查看器检查候选。将选中物件加入选材篮，导出原件或经核实的依赖。工程预查、离线模拟和真实接收分别留有记录。
- 中文和英文界面。外部 AI 客户端默认无法访问，桌面授权后才可使用本机 MCP。高风险动作仍由人在可信界面核实。

## 资料库与检索

本次更正了检索模型对查询与资料库文档的输入方式。人工展示名和原文件名分别保留，确认标签、别名和已核实属性可参与新索引。更新索引前会保留可用的旧代。不要把不同编码代次拼成一次跨库智能查询。展开列表可能包含主体不符的结果，检索也可能为空。

仅对本版支持的库格式执行备份与升级。系统不会自动下载模型或全局安装插件。

## For first-time users

- Link folders or collect separate copies. Inspect original locations, duplicates and dependencies.
- Search by name, confirmed title and metadata. Apply explicit dimensions, format and color filters. Unknown measurements remain distinct. An offline source does not mean the file was deleted.
- Inspect images and static models, collect a basket, and export originals or verified dependencies. Project preflight, simulated delivery and actual receipt are separate actions.
- Choose Chinese or English. Local MCP access starts disabled and requires explicit approval. High-risk changes require confirmation on a trusted surface.

## Libraries and search

This release corrects how the optional model handles queries and catalog documents. It retains manual titles and original names and uses confirmed tags, aliases and verified facts in a fresh index. Keep the compatible previous generation until the new one is verified. Align library encodings for combined semantic queries. Suggestions can contain unrelated subjects and valid searches may return no matches.

Only use format upgrades on supported catalogs. No automatic model download or global plug-in installation.


## 1.0.0 开源与集成 / Source and integrations

模型、图片及 UE 包的离线检查共用一个受限的 C# 媒体进程。桌面源码随正式版提供，品牌权保留。完整源码包含 Blender 插件。安装时可单独下载插件 ZIP。UE 5.9 的 SceneTroveBridge 自研源码包含在完整源码及独立 ZIP 中，需自行编译。Windows 文件未签名。干净系统安装、修复、升级与卸载未实测。

One managed reader handles bounded media and package processing. Desktop source is included under Apache-2.0. Branding is reserved. The Blender add-on is in the same repository and also available as an installable ZIP. The UE 5.9 integration is available as source in the repository and in its own ZIP. Build it separately. Windows binaries are unsigned. Installation, repair, upgrade and removal have not been tested on a clean system.

**集成预览**　模块、命令、归档和回执标识已更新。既有宿主实测记录来自更名前的版本。新插件仅完成源码和桌面协议核对，尚未在宿主内复验。请使用配套版本和独立测试工程。

**Integration preview**  Module, command, archive and receipt identifiers changed. Host results refer to earlier builds. This revision has source and desktop protocol checks only. Use the matching plug-in in a separate test project.
