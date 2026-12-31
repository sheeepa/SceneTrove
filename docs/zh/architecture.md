# 架构与程序边界

拾景采用 C# 模块化单体。桌面与 MCP 通过统一的业务层执行已授权请求，资料库管理写入。五个业务领域分别负责资料库、资产档案、检索选材、查看检查和交付。

![桌面与 MCP 共享业务核心，独立读取与本机推理组件按需运行](../../media/guide/core-zh.svg)

## 程序职责

| 程序 | 职责 | 边界 |
| --- | --- | --- |
| SceneTrove.Avalonia.exe | 桌面与资料库会话 | 在本机确认来源、范围和敏感操作 |
| SceneTrove.Mcp.exe | 本机 stdio 入口 | 使用匹配桌面已批准的连接，不能自行授权 |
| SceneTrove.SceneWorker.exe | 独立内容读取 | 与配套依赖一起核验，禁止混用其他构建 |
| SceneTrove.PresetWorker.exe | 检查预设处理 | 规则为纯数据，用户不提供可执行脚本 |

## 源码定位

可从源码根目录对照下列路径核对界面、应用层与插件行为。此文档包只附说明和配图。

```text
desktop/Avalonia/
desktop/Presentation/
desktop/StudioHost/
desktop/Modules/
desktop/Adapters/
desktop/Storage/
desktop/Mcp/ToolCatalog.cs
tools/native_encoder.py
integrations/UnrealEngine/SceneTroveBridge/
integrations/Blender/scenetrove_bridge/
```
