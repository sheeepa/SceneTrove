# 源码与依赖 / Source and dependencies

[Apache License 2.0](LICENSE) 与 [NOTICE](NOTICE) 适用于桌面和 UE 自研代码。同一仓库中的 Blender 插件位于 `integrations/Blender/scenetrove_bridge/`，单独适用 GPL-3.0-or-later。品牌、界面展示图、第三方运行组件、宿主及外部模型分别适用其本身的条款。自行构建或分发前请核对[使用与转发说明](TERMS.md)及[品牌说明](guide/Notices/Brand.md)。

| 位置 | 内容 |
| --- | --- |
| desktop/Avalonia、Presentation、StudioHost | Windows 界面、交互和应用组合 |
| desktop/Modules、Kernel、UseCases | 资料库、资产档案、检索选材、查看检查、交付及共用业务规则 |
| desktop/Adapters、Storage、Platform | 资料库持久化、授权、文件访问与本机组件 |
| desktop/Mcp、PresetWorker、SceneWorker | 受控客户端入口、数据预设和静态场景读取器 |
| desktop/SceneWorker、desktop/Adapters/Formats | C# 隔离进程、受限依赖读取、静态场景及 UE 包事实检查 |
| tools/native_encoder.py、release/PublicComponents.json | 本机推理适配脚本与兼容组件描述 |
| build.py、packaging_windows.py、packaging | 从源码构建桌面、整理运行库、生成便携包与可选安装器 |
| checks | 直接检查本次编译出的业务程序集 |

.NET 项目各自带有 packages.lock.json。工具链和离线参数参见 [BUILD.md](BUILD.md)。应用不随包提供额外模型、训练数据、Python 运行环境或引擎。发布附件中的 Components.csv 和 CycloneDX 清单对应带品牌的 Windows 制品。自行构建并改动依赖后请重新核对自己的文件清单。

- [运行文件及上游地址](guide/Notices/Sources.md)
- [第三方声明](guide/Notices/ThirdPartyNotices.md)
- [桌面组件及摘要](guide/Notices/Desktop/Components.txt)
- [Windows .NET 条款](guide/Notices/DotNet/LICENSE.txt)
- [WiX 引导程序许可](guide/Notices/WiX/MS-RL.txt)

## English

The Apache License covers original desktop and UE code. Names, logos, screenshots, third-party packages, external models and host software have separate terms. Check the linked notices and brand policy. The application comprises the C# desktop and MCP entry point, business modules and adapters, an isolated preset worker, a managed scene and format reader and an embedded local Python adapter. Managed dependencies are pinned per project. The published inventory describes the branded downloads. Review dependencies and notices again when redistributing a modified build.

The Blender add-on lives in this repository at `integrations/Blender/scenetrove_bridge/` under GPL-3.0-or-later. The installation ZIP contains exactly those files. The desktop communicates through files and can be built without it. The optional SceneTroveBridge editor plug-in is provided as Apache-2.0 source under `integrations/UnrealEngine/SceneTroveBridge` and as a separate ZIP. It requires a separately licensed Unreal Engine installation. The code license excludes Epic technology and trademarks.
