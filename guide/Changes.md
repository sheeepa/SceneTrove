1.0.0

# 拾景 SceneTrove 1.0.0 · 版本变更 / Release notes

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
