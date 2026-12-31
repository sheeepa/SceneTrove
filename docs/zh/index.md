# 拾景 SceneTrove 产品手册

**新一代开源数字资产管理系统**

拾景将图片、贴图、静态模型和受支持的工程资产组织在本机资料库中。可以链接已有目录，保留原有文件结构。整理、名称查找、基础检查和取回原件均可离线使用，无需账号或 AI 模型。

[首次安装](install.md)　 /　 [创建第一个资料库](quick.md)　 /　 [支持格式](formats.md)　 /　 [遇到问题](troubleshoot.md)

![拾景图库、资料库导航及资产详情](../../media/gallery-zh.png)

## 选择工作流程

| 能力 | 从这里开始 |
| --- | --- |
| 全面 | [链接与收集](sources.md)、[主包](packs.md)、[跨库选材](across.md)、[交付](export.md)、[恢复](backup.md) |
| 强大 | [三维查看](models.md)、[贴图与通道](images.md)、[依赖追溯](relations.md)、[批量检查](checks.md) |
| 先进 | [多模态检索](smart.md)、[本机推理](components.md)、[MCP 工具参考](tools.md) |
| 现代 | [软件架构](architecture.md)、[任务管理](tasks.md)、[数据与隐私](privacy.md) |
| 开源 | [独立构建](build.md)、[许可与贡献](license.md) |

## 本版范围

本手册适用于 Windows 11 x64 的 **1.0.0** 未签名正式版。资料库格式 4。程序不自动更新。已拆包核对两种发行形式并在本机隔离环境启动，未在干净系统实装、修复或卸载。系统输入法、真实剪贴板和物理拖放需要单独确认。

> 本版将程序、资料库标识、MCP、插件和归档统一到 SceneTrove。请全新安装。旧版 Shijing 数据请留给原程序和配套备份，详见[更换版本](install.md)。

## 1.0.0 版本变化

本版采用独立安装身份和用户数据位置，桌面入口为 `SceneTrove.Avalonia.exe`，MCP 使用 `SceneTrove.Mcp.exe`。UE 模块为 `SceneTroveBridge`，Blender 操作符前缀为 `scenetrove.`。使用同版归档清单 `SceneTroveArchive.json`。旧工程回执和旧库不自动转换。应用与插件独立安装，详见[版本与目录](install.md)。
