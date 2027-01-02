[拾景首页](README.md) · [功能索引](CAPABILITIES.md) · [English](PRODUCT.en.md)

**1.1.0-beta.1 · 未签名预发行版**　拾景可以按已连接 UE 工程搜索，按 Alt+B 选中已有资产，也可以从内容浏览器返回资产或资产包。新增本地规则识别资产包、分项授权的 MCP 操作和工程搜索范围。建议解压到新目录并新建测试库，保留正式版和独立备份。

# 拾景产品手册

[开始使用](#start) · [能力全览](#features) · [使用示例](#why) · [AI 协作](#agent) · [工程与插件](#bridge) · [架构与源码](#architecture)

**首次安装 SceneTrove 请新建资料库。** [换版与备份](guide/Changes.md)

<a name="start"></a>

## 拿一个小文件夹，试一次选材

1. [下载便携版](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTrovePortable.zip)，[核对 SHA-256](guide/Acceptance.md)，完整解压到新目录，运行 `App\SceneTrove.Avalonia.exe`。
2. 选空目录建库，点击「链接目录」，选择已备份的一小份素材。
3. 按 <kbd>Ctrl</kbd> + <kbd>F</kbd> 查找，双击检查，按 <kbd>Ctrl</kbd> + <kbd>B</kbd> 加入选材篮。核对依赖后导出到新目录。

> **预发行版（未签名）。** Windows 可能提示未知发布者。摘要只能核对内容，不能证明发布者身份。保持系统防护开启，来源存疑或系统阻止时请停止。尚未在干净系统实测安装、升级、修复和卸载。

[快速开始](QUICKSTART.md) · [中文指南](guide/Guide.zh.md) · [常见问题](FAQ.md) · [备份与恢复](guide/Recovery.md) · [版本记录](guide/Changes.md) · [隐私](guide/Privacy.md)

<a name="features"></a>

## 拾景能做什么？

| 能力领域 | 主要功能 | 实际用法 |
| :--- | :--- | :--- |
| **[建库与浏览](CAPABILITIES.md#library)** | 链接目录、收集文件夹与 ZIP、离线浏览 | 原件可留在原处。素材盘断开后，仍能查看获准的缓存预览、修改标签。 |
| **[资产包](CAPABILITIES.md#packs)** | 自动分包、拆分合并、固定成员、目录规则 | 整包共享作者、来源和标签，单件可以例外。调整归属不移动原件。 |
| **[档案整理](CAPABILITIES.md#records)** | 分级标签、别名、评分、自定义字段、许可记录 | 用 CSV 或 JSON 批量整理，提交前预览差异，改错可撤回。 |
| **[精确筛选](CAPABILITIES.md#filters)** | 名称、路径、主色、格式、尺寸、智能集合 | 区分整件与部件，分开筛选宽、深、高。缺少尺寸或单位时单列待核。 |
| **[智能检索¹](CAPABILITIES.md#search)** | 中英文、参考图、图文联合、多视角匹配 | 在参考图上补一句描述，查看命中的视角。需要进一步核对时再主动深搜。 |
| **[跨库选材](CAPABILITIES.md#selection)** | 多库查询、收藏、选材篮、对比、场景方案 | 一次可加 8 个外库。对比 2 到 4 件候选，保留选定修订、备选和理由。 |
| **[图像与贴图](CAPABILITIES.md#images)** | RGBA 取样、曝光、平铺、材质球 | 检查接缝、法线方向与 ORM 通道，预览常见 HDR 和部分 EXR 文件。 |
| **[三维检查](CAPABILITIES.md#models)** | 材质、白模、线框、面法线、UV 棋盘格 | 单独检查材质槽、尺寸和面数。支持部分静态 glTF / GLB 的 PBR 预览。 |
| **[关系与修订](CAPABILITIES.md#relations)** | 多格式关联、依赖反查、修订对比、断链修复 | 从贴图反查共用它的模型。符合条件的 OBJ 和外置 glTF 可另存修复副本。 |
| **[质量检查](CAPABILITIES.md#checks)** | 选材体检、自定义规则、批量报告 | 保存尺寸和面数预设，批量导出报告。核对缺件和已登记的许可。 |
| **[文件交付](CAPABILITIES.md#files)** | 原件取回、依赖打包、归档还原 | 提前查重名、磁盘空间和复制权限。传输中断后按原记录复核。 |
| **[工程交付](CAPABILITIES.md#projects)** | 离线预查、模拟演练、定向发送、回执 | 先看哪些文件会新增、复用或受阻。接收端确认导入，重开后核实结果。 |
| **[宿主插件²](CAPABILITIES.md#plugins)** | Unreal Engine 5.9.0、Blender 5.2.3 LTS | UE 支持原生包迁入和批量回库。Blender 可接收静态单网格 GLB 或 PNG。 |
| **[本机模型¹](CAPABILITIES.md#local-ai)** | 组件复用、增量索引、断点续建、回退 | 保留有效旧索引。一个 UE 编辑器空闲时，可为本次会话开启 CPU 前台查找。 |
| **[AI 协作](CAPABILITIES.md#mcp)** | MCP 配对、范围授权、两库查询、任务委托 | 允许助手检索和选材，原件与路径分别授权。可按连接撤权。 |
| **[备份与迁移](CAPABILITIES.md#recovery)** | 每日备份、旧库升级、迁移 ZIP、独立恢复 | 迁移包带走完整资料库快照和所选文件，另列出需要自行保管的原件。 |
| **[日常运行](CAPABILITIES.md#desktop)** | 中英文界面、快捷键、托盘、缓存、诊断 | 可暂停 AI 索引，让目录扫描继续。退出前查看未完成的任务。 |

¹ 智能检索需另备[本机组件和兼容索引](guide/Notices/Consent.md)。不开 AI 也能整理、查找、检查和取回原件。<br>
² 插件单独下载，适用范围见[已验证的宿主版本与输入](guide/Compatibility.md)。

**[查看全部 77 组操作、使用条件和源码入口](CAPABILITIES.md)**

<a name="why"></a>

## 工作流示例

### 用现有目录建库，保留熟悉的文件结构

选一个已有目录就能开始。你可以把同一件家具的 FBX、GLB 和渲染图关联起来，在图库里折叠浏览，交付时再选具体文件。哪天要换电脑，按[迁移指南](guide/Recovery.md)核对清单，就知道哪些原件还需要另外带走。

### 从“看着合适”到“确实放得下”

墙边只剩 **70 厘米**。用参考图和“绿色靠背、木扶手”找候选，再把宽度上限设为 700 mm。下图的模型宽 641 mm，还剩 **59 mm**。缺少尺寸或单位的物件会单列待核。

![拾景三维查看器中的休闲椅。模型尺寸为 641 × 681 × 914 mm](media/model-zh.png)

<kbd>1</kbd> 材质　 <kbd>2</kbd> 白模　 <kbd>3</kbd> 线框　 <kbd>4</kbd> 面法线　 <kbd>5</kbd> UV 棋盘格

### 改一张贴图之前，先看谁在用它

假设椅子、书桌和柜子共用一种木纹。沿模型向下能找到材质和贴图，从贴图往回查能看见已确认的使用者。即使主文件没变，也可以核对依赖有没有换过。

![依赖关系示意。三件家具通过同一种材质共用一张木纹贴图，可从贴图反查已知使用者](media/guide/links-zh.svg)

### 记住选了哪一版，也记住为什么选它

把不同库里的道具放进同一个选材篮。固定集合记录你选中的修订，场景方案保留备选和选择理由。半年后再打开，外库里的文件如果换了版本，拾景会提示复核。要保留当时的文件，可另做[资产归档](CAPABILITIES.md#files)。

<details>
<summary>查看贴图检查器与选材篮的真实界面</summary>

[![拾景贴图检查器，查看颜色通道、平铺和材质球](media/image-en.png)](media/image-en.png)

![选材篮中的六件演示素材，可以核对物件、保存方案和导出文件](media/basket-zh.png)

</details>

<a name="agent"></a>

### 让 AI 参与选材，由你决定它能看什么

“在这两个家具包里，找出宽度不超过 70 厘米的椅子，放进选材篮。”

你可以只授权检索和选材，不开放原件或真实路径。MCP 默认关闭，已批准的连接也能单独撤权。

<details>
<summary>查看 MCP 检索参数与授权边界</summary>

桌面配对后，客户端可向 `search_assets` 传入以下参数。这个例子按名称和毫米宽度查询，不需要 AI 模型。

```json
{
  "query": "chair",
  "mode": "name",
  "kind": "model",
  "max_width_mm": 700,
  "limit": 8
}
```

连接须经桌面批准。路径、原件和写入操作分别授权。撤权能停止后续访问，无法收回已经交出的信息。外部 AI 客户端可能将内容转发给其他服务。

[配置、权限与停用](guide/MCP.md) · [隐私说明](guide/Privacy.md)

</details>

<a name="bridge"></a>

## 从资产库到工程，再回到资产库

普通文件导出无需插件。需要工程往返时，先预查依赖、许可与冲突，核对目标工程后发送。在编辑器中确认导入，保存并重开工程，核实实际接收和复用结果。选中想在下个项目复用的资产，就能把它们送回拾景。

![工程往返示意。预查选材、交付至 UE 或 Blender、重开核实，然后主动选择资产回库](media/guide/bridge-zh.svg)

- **Unreal Engine 5.9.0**　[插件源码 ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveBridge-UE5.9-Source.zip) · [构建指南](guide/UE.md)　需对应的引擎和 C++ 工具链。已验证单材质槽静态 FBX、PNG 和特定原生依赖组。
- **Blender 5.2.3 LTS**　[插件 ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveBlender.zip) · [配置指南](guide/Blender.md)　以自包含的单网格静态 GLB 或 PNG 开始，已验证范围以后台数据操作为主。

<a name="architecture"></a>

## 开源与架构

拾景桌面免费使用，无需订阅或厂商账号。桌面、MCP、读取器、本机推理适配器和自研 UE 插件代码采用 [Apache-2.0](LICENSE)，可以按许可用于商业项目。Blender 插件采用 [GPL-3.0-or-later](integrations/Blender/scenetrove_bridge/COPYING)。[品牌与展示图](guide/Notices/Brand.md)、外部组件和素材各有[使用条件](TERMS.md)。

**两个入口，共用一套 C# 业务核心。** 拾景采用 .NET 10 模块化单体。Avalonia 桌面与 MCP 共用权限校验、任务、回执和撤回规则。每个资料库同一时间只有一个写入方。本机推理按需运行，没有直接写入资料库或工程的权限。

![架构示意。桌面和 MCP 共用五个业务领域，按需调用独立的场景读取与本机推理组件](media/guide/core-zh.svg)

<details>
<summary>展开源码导航与组件说明</summary>

- **数据有归属。** 每个资料库使用独立的 [SQLite 存储](desktop/Adapters/Storage/CatalogStore.cs)，同一库只有一个写入方。跨库查找按次授权，[备份与恢复](desktop/StudioHost/LibraryBackup.cs)可独立进行。
- **复杂输入有边界。** 静态场景交给独立进程，复用 SharpGLTF、Prowl.Clay 等专业库。模型引用另一份文件时，先由[配套文件读取逻辑](desktop/Adapters/Formats/CompanionReads.cs)核实请求。
- **AI 按需启停。** [本机推理进程](desktop/Adapters/ModelServices/ModelWorker.cs)按需运行，不能直接写入资料库或工程。停用 AI 时保留索引和人工整理记录，基础检索与原件取回照常可用。

| 想了解 | 从源码看 |
| --- | --- |
| 桌面和数据 | [C# / .NET 10 与 Avalonia](desktop/Avalonia/StudioWindow.axaml) · [SQLite 存储](desktop/Storage/Storage.csproj) · [业务模块](desktop/Modules/Modules.csproj) |
| 模型如何进入视口 | [独立场景读取进程](desktop/SceneWorker/Program.cs) · [格式适配](desktop/Adapters/Formats/FormatInspector.cs) · [三维材质视口](desktop/Avalonia/MaterialViewport.cs) |
| AI 能访问什么 | [MCP 服务](desktop/Mcp/ToolCatalog.cs) · [本地检索](desktop/Modules/Search/Application/VectorSearch.cs) · [可选 Python 编码器](tools/native_encoder.py) |
| 工程如何接收资产 | [UE 项目插件](integrations/UnrealEngine/SceneTroveBridge/README.md) · [Blender 插件](integrations/Blender/scenetrove_bridge/__init__.py) |

[下载完整源码](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTrove-1.1.0-beta.1-Source.zip) · [从源码构建](BUILD.md) · [依赖清单](DEPENDENCIES.md) · [校验工具](verify_release.py) · [使用与转发条款](TERMS.md)

</details>

### 参与拾景

**1.1.0-beta.1 已发布预发行版。** 试着从自己熟悉的素材包里找一件资产，检查并导出。哪一步替你省了时间？哪一步还得回到资源管理器？欢迎分享体验，请先隐去私人路径和未授权内容。

[反馈搜索结果](https://github.com/sheeepa/SceneTrove/issues/new?template=02-search.md) · [报告问题或提建议](https://github.com/sheeepa/SceneTrove/issues/new/choose) · [参与贡献](CONTRIBUTING.md) · [安全联系](SECURITY.md)
