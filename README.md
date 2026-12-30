<h1 align="center">拾景 Shijing</h1>

<p align="center">我们的目标</p>
<h2 align="center">打造世界上功能最全面、能力最强大、架构最现代的开源资产库软件。</h2>

<p align="center">
  <strong>从第一张参考图到整套工程资产，让创作者和 AI 共用一座资产库。</strong><br>
  跨库图文检索 · 三维与材质检查 · 依赖追踪 · UE 与 Blender 双向交付 · MCP
</p>

<p align="center">
  <strong>免费开源</strong> · 本地优先 · 无需账号 · 中英双语 · Windows 11 x64 · <strong>1.0 公开预览</strong> · 未签名
</p>

<p align="center">
  <a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingPortable.zip"><strong>下载便携版 ZIP</strong></a>　·　
  <a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingSetup.exe">安装版 EXE</a>　·　
  <a href="https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1">发行说明与校验表</a>　·　
  <a href="QUICKSTART.md">快速开始</a>　·　<a href="#compare">同类工具对比</a>　·　<a href="#architecture">技术架构</a>　·　
  <a href="README.en.md">English</a>
</p>

![拾景的本地图库。左侧按资产包和目录浏览，中间挑选道具，右侧查看原图、属性和取回操作](media/gallery-zh.png)

## 一张贴图背后，藏着多少资产？

你准备替换一张木纹贴图。它被哪些材质引用？哪些模型共用它？上次交给引擎的是哪个版本？如果让 AI 帮忙整理，能不能只让它看某两个资产包，连原始路径都不交出去？

一件资产可以有多个文件，一份文件也可以被多件资产共用。拾景把文件、物件、依赖、修订和工程使用记录连起来，让你能从一张图往前查来源，往后查影响。

| 我们追求什么 | 1.0 公开预览已经能做什么 |
| --- | --- |
| **全面，覆盖资产的整个生命周期** | 原位链接或收集副本，批量整理标签与自定义字段，跨库检索和选材，检查模型与贴图，交付到 Unreal Engine 或 Blender，再把选中的资产带回库里。 |
| **强大，能回答专业制作里的难题** | 从参考图找候选，用实测尺寸筛掉不合适的模型。顺着模型查缺失的贴图，反过来从贴图查共享它的模型。选定版本后，把使用许可和配套文件一起核对。 |
| **现代，让人和 AI 在同一套规则下工作** | 桌面和 MCP 共用业务规则。给助手开放指定资产包，单独控制预览、原件和写入权限。先看变更计划，再确认执行，通过回执核实结果。 |

**数据留在你手里。** 直接链接已有文件夹，无需迁移整个素材库。断开网络、不安装 AI 组件，仍然能查找、筛选、查看和导出原件。已知关系按授权范围显示，空列表不保证没有其他引用。

## 从参考图到工程，拿一把椅子试试

墙边只剩 **70 厘米**。你记得那把椅子有绿色靠背和黄色抱枕，却想不起它躺在哪个素材包里。就算找到了效果图，你还得确认模型有多宽、面数多不多、贴图齐不齐。

**拿图里的 GLB 试试。** 模型宽 641 mm，放进 700 mm 的空位，横向还剩 59 mm。它有 3,536 个三角面、4 个材质槽和 4 张预览贴图。打开工程前，你已经能决定要不要留下它。

![拾景三维查看器中的休闲椅 GLB，右侧显示 641 × 681 × 914 mm、3,536 个三角面和 4 个材质槽](media/model-zh.png)

*上方图库里的方形渲染图是 PNG。这里旋转查看的是模型本身。拾景用简化光照预览，最终材质请在目标软件中确认。*

| 选材时的问题 | 在拾景里试试 |
| --- | --- |
| 只记得长相，搜什么？ | 有图就用本机智能搜索，支持中英文描述、参考图和图文组合。没装组件也能用原名、相对路径、展示名和标签。 |
| 能放进这个位置吗？ | 把最大宽度设为 **700 mm**，再按深度、高度、主色或格式筛选。尺寸未知的物件单列待核，不当作符合。常用条件可以保存为智能集合。 |
| 这几件选哪件？ | 同时对比 **2–4 件**的尺寸、三角面和材质槽。在三维查看器按 <kbd>1</kbd> 到 <kbd>5</kbd> 切换材质、白模、线框、面法线和 UV 棋盘格。 |
| 这张贴图还被谁用着？ | 打开「依赖与版本」，从模型追到材质和贴图，也能从贴图反查已知的使用者。缺件、版本变化和未核实项分开看。 |
| 换个工程还能找到这一组吗？ | 从授权的多个库把候选加入选材篮，保存选定项、备选和理由。重开方案时，失效引用会提示复核。 |

| 检查贴图 | 收好一整组道具 |
| :---: | :---: |
| [![英文贴图检查器，可分别查看 RGBA 通道、平铺和材质球](media/image-en.png)](media/image-en.png) | [![选材篮内的六件演示素材与右侧文件详情](media/basket-zh.png)](media/basket-zh.png) |
| 拆看 RGBA，检查接缝、法线和 ORM，在材质球上看效果。调整预览不改原图。 | 用「选材体检」核对规格、依赖和已登记的使用许可，再导出原件与确认过的配套文件。 |

支持查看静态 **GLB、glTF、OBJ、部分 FBX 7.x**，以及 **PNG、JPEG、TGA、Radiance HDR、部分 EXR**。已测格式和限制见[兼容性矩阵](guide/Compatibility.md)。

## 现在就试，拿一个小文件夹就行

> [!IMPORTANT]
> **无签名预览版**。Windows 可能提示未知发布者或阻止运行。请从[本仓库的发行页](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1)下载并[核对 SHA-256](guide/Acceptance.md)。摘要只能核对文件内容，不能证明发布者身份。请保持系统防护开启，来源不明或系统阻止时请停止。尚未在干净 Windows 系统实测安装、升级、修复和卸载。首次建议用便携版和独立测试库，先备份原件和资料库。

1. **打开拾景。** 将便携 ZIP 完整解压到新的可写目录，运行 `App\Shijing.Avalonia.exe`。程序自带 .NET 运行时。
2. **建空库，链接目录。** 选择一个空目录建库，再用「链接目录」指向素材所在的位置。想保留独立副本时用「收集文件」。
3. **做一次选材。** <kbd>Ctrl</kbd> + <kbd>F</kbd> 搜索，双击看详情。用 <kbd>Ctrl</kbd> + <kbd>B</kbd> 加入选材篮，核对依赖后点「导出文件」，把结果放进新目录。

[中文指南](guide/Guide.zh.md) · [常见问题](FAQ.md) · [备份、迁移与回退](guide/Recovery.md) · [更新记录](guide/Changes.md)

## 从资料库到 UE 和 Blender，再回到资料库

普通文件导出无需插件。要在宿主里接收、复用或把选中资产送回拾景，按需下载对应插件。**桌面和两个插件的源码都在这个仓库。**

| 宿主与已验范围 | 可以尝试的流程 | 获取 |
| --- | --- | --- |
| **Unreal Engine 5.9.0** · Win64 · CL 61469031 | 接收单材质槽静态 FBX 与 PNG，定位到内容浏览器。也验证了静态网格、材质和纹理组成的特定 `.uasset` 依赖组，可复用或选中回库。 | [插件源码 ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBridge-UE5.9-Source.zip) · [构建指南](guide/UE.md) |
| **Blender 5.2.3 LTS** · Windows | 以自包含的单网格静态 GLB 或 PNG 试跑接收、保存、重开、复用和回库。撤回只处理符合保护条件的本批新增项。 | [插件安装 ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBlender.zip) · [配置指南](guide/Blender.md) |

UE 附件需要自行准备对应引擎和 C++ 工具链编译。Blender 的验证以后台数据操作为主。请先在独立测试工程中试用，其他版本、动画、骨骼和复杂材质不在本次验证范围内。

## 用一张图搜，或者让 AI 帮你挑

**本机智能搜索**　选一张 PNG 或 JPEG，再加一句「木扶手，绿色靠背」。用实测宽度收窄范围，展开相似候选逐件检查。深度复核只在你主动选择后运行。检索可能误收或漏检，找不到时也可以回到名称模式。

智能检索需要另备[完整离线组件和兼容索引](guide/Notices/Consent.md)。Windows 包不含模型权重或 Python 推理环境，也不会自动下载。

**MCP 客户端**　可以把「帮我从这两个素材包里挑几把宽度不超过 70 厘米的椅子」交给支持本机 MCP 的助手。你决定这次连接能看哪些库和资产包、能做哪些操作。

<details>
<summary>查看一个真实的检索参数示例与授权边界</summary>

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

MCP 默认关闭，连接须经桌面批准。路径、原件和写入操作分别授权。撤权能停止后续访问，无法收回已经交出的信息。外部 AI 客户端可能将内容转发给其他服务。

[配置、权限与停用](guide/MCP.md) · [隐私说明](guide/Privacy.md)

</details>

<a name="compare"></a>

## 拾景与 16 款资产工具的工作流对比

**拾景把专业资产管理、三维检查、跨软件交付和 AI 自动化放进同一个免费开源项目。** 你可以从自己最常做的任务出发，看看拾景能接下哪一段工作，哪些环节适合继续用熟悉的工具。

| 工具 | 适合它的任务 | 拾景能帮你做什么 |
| --- | --- | --- |
| [Connecter Suite](https://connecterapp.com/) | 在 3ds Max、UE、Blender 等多款宿主之间管理 3D 素材，支持本地 AI 标注和 MCP。 | 桌面、资产读取器、MCP 授权和两款插件全部开源。可以检查每一步如何读取、授权和交付。 |
| [Eagle](https://en.eagle.cool/) | 从网页收集灵感，用颜色、描述和相似图片找参考。 | 从参考图继续找模型，用真实尺寸筛选，再对比网格和材质槽。 |
| [Kstudio Project Manager](https://3d-kstudio.com/product/project-manager/) | 在 3ds Max 里管理模型、材质与灯光，查找相似素材、批量重连贴图。 | 在打开宿主之前检查不同来源的静态模型，按需要交给 UE 或 Blender。 |
| [Adobe Bridge](https://www.adobe.com/products/bridge.html) | 批量编辑元数据，用集合、筛选和元数据搜索整理创意文件。 | 想知道某张贴图改动会影响哪些已知模型，可以沿引用关系反查。 |
| [Perforce P4 DAM](https://www.perforce.com/products/p4/p4-dam) | 在 P4 版本管理基础上进行团队审阅、标注和动画检查。 | 个人创作者可以直接链接本机文件夹，先完成选材和依赖核对，无需搭建版本服务器。 |
| [Anchorpoint](https://www.anchorpoint.app/) | 用 Git 管理美术和游戏工程版本，协调大文件锁定。 | 用拾景挑出本次工程所需的原件和依赖，再交给团队已有的版本管理流程。 |

<details>
<summary>再看 10 款工具 · 灵感收集、图库管理、场景搭建与资产获取</summary>

| 工具 | 适合它的任务 | 拾景能帮你做什么 |
| --- | --- | --- |
| [Billfish](https://www.billfish.cn/) | 从网页收集素材，整理灵感，以图搜图。 | 用参考图找候选，再核对模型单位、尺寸和缺件。 |
| [Pixcall](https://pixcall.com/) | 在多台设备之间同步素材库，支持云端和移动存储。 | 优先在本机按授权范围跨库查找，合并选材。 |
| [PureRef](https://www.pureref.com/handbook/) | 把多张参考图放在同一块画板上推敲构图和气氛。 | 根据定下来的参考图寻找本地模型，保存方案与备选。 |
| [digiKam](https://www.digikam.org/about/) | 管理摄影图库、RAW 文件和照片元数据。 | 做材质时可分通道查看贴图，检查法线和平铺接缝。 |
| [XnView MP](https://www.xnview.com/en/xnviewmp/) | 浏览、编辑、转换多种图片格式。 | 把图像放回模型和材质的上下文里，检查配套关系。 |
| [Polygonflow Dash](https://www.polygonflow.io/) | 在 UE5 内跨工程浏览资产、散布物件和搭建场景。 | 在工程外先按实测尺寸和面数比较候选，再决定导入什么。 |
| [UE Content Browser](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | 在 Unreal 工程里组织、筛选和使用原生资产。 | 将工程外的参考图、源模型与获准的 UE 资产放进同一套选材流程。 |
| [ResourceSpace](https://www.resourcespace.com/) | 开源的团队数字资产管理，强调元数据、检索和工作流。 | 优先在 Windows 本机查看三维模型、检查贴图和导出依赖。 |
| [Fab](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | 从市场查找并获取可用于不同引擎的资产。 | 下载后把已获许可的素材与自己的作品一起管理，保留来源记录。 |
| [Chaos Cosmos](https://www.chaos.com/cosmos) | 为可视化项目挑选 Chaos 生态中的成品 3D 资产。 | 从自建目录和不同来源的已有文件里做选择。 |

</details>

*产品名链接到官方页面或文档。表格按使用场景选取代表性工具，不作性能排名。功能随版本、套餐和插件而异，未列出的能力不代表不支持。*

<a name="architecture"></a>

## 现代架构，打开源码就能看见

**一套 C# 业务核心，两个操作入口。** 拾景采用 .NET 10 模块化单体，围绕资料库、资产档案、检索选材、查看检查和交付组织业务。Avalonia 桌面与 MCP 客户端共用应用用例，外部助手不能绕过桌面授权直接改库。

- **数据有归属。** 每个资料库使用独立的 [SQLite 存储](desktop/Adapters/Storage/CatalogStore.cs)，同一库只有一个写入方。跨库查找按次授权，[备份与恢复](desktop/StudioHost/LibraryBackup.cs)可独立进行。
- **复杂输入有边界。** 静态场景交给独立进程，复用 SharpGLTF、Prowl.Clay 等专业库。模型引用另一份文件时，先由[配套文件读取逻辑](desktop/Adapters/Formats/CompanionReads.cs)核实请求。
- **AI 按需启停。** [本机推理进程](desktop/Adapters/ModelServices/ModelWorker.cs)按需运行，不能直接写入资料库或工程。停用 AI 时保留索引和人工整理记录，基础检索与原件取回照常可用。

### 免费使用，完整源码开放

**拾景桌面免费使用。** 桌面、MCP、读取器、本机推理适配器和自研 UE 插件代码采用 [Apache-2.0](LICENSE)。Blender 插件单独采用 [GPL-3.0-or-later](integrations/Blender/shijing_bridge/COPYING)。[品牌与展示图](guide/Notices/Brand.md)、第三方依赖、宿主和可选模型分别适用各自条款。

| 想了解 | 从源码看 |
| --- | --- |
| 桌面和数据 | [C# / .NET 10 与 Avalonia](desktop/Avalonia) · [SQLite 存储](desktop/Storage) · [业务模块](desktop/Modules) |
| 模型如何进入视口 | [独立场景读取进程](desktop/SceneWorker) · [格式适配](desktop/Adapters/Formats) · [三维材质视口](desktop/Avalonia/MaterialViewport.cs) |
| AI 能访问什么 | [MCP 服务](desktop/Mcp) · [本地检索](desktop/Modules/Search) · [可选 Python 编码器](tools/native_encoder.py) |
| 工程如何接收资产 | [UE 项目插件](integrations/UnrealEngine/ShijingBridge/README.md) · [Blender 插件](integrations/Blender/shijing_bridge/__init__.py) |

[下载完整源码](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/Shijing-1.0.0-Source.zip) · [从源码构建](BUILD.md) · [依赖清单](DEPENDENCIES.md) · [校验工具](verify_preview.py) · [使用与转发条款](TERMS.md)

## 让你的工作流决定拾景的下一步

**1.0 正在公开试用。我们会根据真实项目中的反馈决定何时结束预览。** 欢迎拿一份你熟悉的素材包，走一遍「查找 → 检查 → 导出」。哪一步替你省了时间？哪一步还得回到资源管理器？如果搜错了，告诉我们你用的查找方式、期待的结果和实际看到的内容。请隐去私人路径，不要上传未获授权的素材或工程。

[反馈搜索结果](https://github.com/sheeepa/Shijing/issues/new?template=02-search.md) · [报告问题或提建议](https://github.com/sheeepa/Shijing/issues/new/choose) · [参与贡献](CONTRIBUTING.md) · [安全联系](SECURITY.md)
