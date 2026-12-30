1.0.0

# Windows 1.0.0 · 版本变更 / Release notes

## 面向首次使用者

- 将分散的目录链接到本机资料库，或收集一份独立副本。任意操作前可核对重复位置、来源和相关文件。
- 按原名、展示名和已确认资料查找。可以用明确的尺寸、格式与主色筛选，未知值单独处理。离线来源不等于文件已经删除。
- 用图片和静态模型查看器检查候选。将选中物件加入选材篮，导出原件或经核实的依赖。工程预查、离线模拟和真实接收分别留有记录。
- 中文和英文界面。外部 AI 客户端默认无法访问，桌面授权后才可使用本机 MCP。高风险动作仍由人在可信界面核实。

## 从早期候选升级

本次更正了检索模型对查询与资料库文档的输入方式。人工展示名和原文件名分别保留，确认标签、别名和已核实属性可参与新索引。更新索引前会保留可用的旧代。不要把不同编码代次拼成一次跨库智能查询。展开列表可能包含主体不符的结果，检索也可能为空。

稳定通道与早期候选使用不同的程序登记和用户数据位置。请先保存独立备份，再从新版本显式打开兼容库。资料库格式 1–3 升至 4 前需要核验备份。没有自动下载、强制更新、随附模型或全局插件安装。

## For first-time users

- Link folders or collect separate copies. Inspect original locations, duplicates and dependencies.
- Search by name, confirmed title and metadata. Apply explicit dimensions, format and color filters. Unknown measurements remain distinct. An offline source does not mean the file was deleted.
- Inspect images and static models, collect a basket, and export originals or verified dependencies. Project preflight, simulated delivery and actual receipt are separate actions.
- Choose Chinese or English. Local MCP access starts disabled and requires explicit approval. High-risk changes require confirmation on a trusted surface.

## Upgrading from a candidate

This release corrects how the optional model handles queries and catalog documents. It retains manual titles and original names and uses confirmed tags, aliases and verified facts in a fresh index. Keep the compatible previous generation until the new one is verified. Align library encodings for combined semantic queries. Suggestions can contain unrelated subjects and valid searches may return no matches.

Stable and preview builds have separate program identities and user data locations. Back up first and select an existing library explicitly. Formats 1–3 require a verified backup before upgrade to format 4. The app does not automatically fetch updates or models, or install host add-ons.


## 1.0.0 开源预览 / Open preview

模型、图片及 UE 包的离线检查共用一个受限的 C# 媒体进程。桌面源码随本次预览提供，品牌权保留。完整源码包含 Blender 插件。安装时可单独下载插件 ZIP。UE 5.9 的 ShijingBridge 自研源码包含在完整源码及独立 ZIP 中，需自行编译。Windows 文件未签名。干净系统安装、修复、升级与卸载未实测。

One managed reader handles bounded media and package processing. Desktop source is included under Apache-2.0. Branding is reserved. The Blender add-on is in the same repository and also available as an installable ZIP. The UE 5.9 integration is available as source in the repository and in its own ZIP. Build it separately. Windows binaries are unsigned. Installation, repair, upgrade and removal have not been tested on a clean system.
