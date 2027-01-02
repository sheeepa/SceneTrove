<h1 align="center">拾景 SceneTrove</h1>

<p align="center"><strong>新一代开源数字资产管理系统</strong></p>

<p align="center">
  <a href="https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTrovePortable.zip"><strong>下载便携版</strong></a>　·　<a href="https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveSetup.exe">Windows 安装版</a>　·　<a href="PRODUCT.md#start">快速开始</a>　·　<a href="README.en.md">English</a><br>
  <sub>Windows 11 x64　·　1.1.0-beta.1 预发行版（未签名）　·　免费使用，无需账号</sub>
</p>

**1.1.0-beta.1 · 未签名预发行版**　拾景可以按已连接 UE 工程搜索，按 Alt+B 选中已有资产，也可以从内容浏览器返回资产或资产包。新增本地规则识别资产包、分项授权的 MCP 操作和工程搜索范围。建议解压到新目录并新建测试库，保留正式版和独立备份。 [UE 双向定位](docs/zh/unreal.md) · [MCP 工具](docs/zh/tools.md)


![拾景桌面主界面，包含资料库导航、资产图库、检索工具与资产档案](media/gallery-zh.png)

<p align="center"><a href="#library">全面</a>　 /　 <a href="#inspect">强大</a>　 /　 <a href="#search">先进</a>　 /　 <a href="#design">现代</a>　 /　 <a href="#open">开源</a></p>

**1.0 是起点。** 我们将与创作者一起，沿着全面、强大、先进、现代、开源这五个方向，持续打磨下一代数字资产管理方案。

<a href="docs/zh/index.md">完整中文手册</a>　·　<a href="docs/en/index.md">English handbook</a>

<a name="library"></a>

## 全面

### 贯穿数字资产的整个生命周期

拾景将资产的收集、组织、检索、查看、检查、选用、交付与维护整合在统一的工作环境中。

无论是灵感参考、图片素材、PBR 贴图、三维模型，还是 Unreal Engine 原生资产，都可以纳入统一的管理体系。支持多资料库、多来源目录和资产包管理，保留原有文件结构，适应个人创作者及专业制作环境的不同需求。

- **多类型资产管理**　统一组织图片、贴图、模型及受支持的工程资源。
- **多资料库与多来源**　集中管理分散在不同位置的资产，支持跨库检索与选材。
- **完整的资产组织体系**　提供分类、标签、别名、属性、收藏、集合、资产包及批量整理能力。
- **完整的工作流程**　覆盖资产收集、整理、查找、检查、使用、交付、备份与恢复。
- **创作软件集成**　提供 Unreal Engine 和 Blender 集成，连接资产库与实际制作工程。

[完整能力表](CAPABILITIES.md)　·　[创作软件集成](PRODUCT.md#bridge)　·　[兼容范围](guide/Compatibility.md)

<a name="inspect"></a>

## 强大

### 深入资产内部的专业解析与检查能力

拾景将三维几何、材质、纹理、技术属性与文件依赖纳入资产档案，为专业制作提供从视觉检查到规格验证的完整支持。

通过关联同一资产的不同格式、修订版本及配套资源，创作者可以在选材与交付前评估资产质量、追溯依赖关系，并核对资源变更的影响范围。

- **专业资产解析**　提取受支持资产的几何数据、实际尺寸、材质槽、纹理属性及文件引用。
- **三维与材质检查**　提供交互式三维预览、线框、面法线、UV 检查、贴图通道分析与材质预览。
- **依赖与版本管理**　支持正反向依赖查询、多格式关联、修订比较及已知使用记录追溯。
- **自定义质量控制**　按制作规范定义检查规则，批量核验技术指标，区分不合格项与待核项。
- **工程级交付**　支持依赖检查、冲突预查、原件导出及受支持的工程资产迁移与回库。

[三维检查](CAPABILITIES.md#models)　·　[贴图与材质](CAPABILITIES.md#images)　·　[依赖与修订](CAPABILITIES.md#relations)　·　[质量检查](CAPABILITIES.md#checks)

<a name="search"></a>

## 先进

### 将多模态检索与 AI 协作融入资产管理

拾景将自然语言、参考图片与资产的视觉信息结合起来，让创作者能够从创作意图出发，在已授权的资料库中检索和筛选资产。

智能检索综合语义相关性与可用的视觉证据，并依据已核实的技术属性执行明确的筛选条件。通过原生 MCP 支持，AI 助手也能在用户授权范围内参与资产管理与选材。

- **多模态语义检索**　支持中英文自然语言检索、以图搜图、图文联合查询与相似资产查找。
- **多视角视觉检索**　利用来源预览与可用的多视角索引进行匹配，展示命中依据。
- **语义与专业筛选**　结合类型、尺寸、颜色等条件筛选候选，区分匹配项、相似备选和待核项。
- **AI 原生协作**　通过 MCP 向获准的 AI 客户端开放检索、整理、选材、检查与交付能力。
- **本机模型管理**　支持离线推理、索引重建与版本切换。模型由用户另行配置，深搜由用户主动发起。

[智能检索](CAPABILITIES.md#search)　·　[本机模型](guide/Notices/Consent.md)　·　[AI 协作与授权](guide/MCP.md)

<a name="design"></a>

## 现代

### 模块化架构与本机运行环境

拾景采用以 C# 为核心的模块化架构，以成熟的专业组件、开放格式与标准协议支撑数字资产的管理、解析和交换。

桌面与 AI 客户端共享业务规则，核心资产管理功能可独立于模型运行，用户可以根据制作环境选择所需的智能能力与宿主集成。

- **现代技术栈**　基于 .NET 10、Avalonia 与 SQLite 构建桌面应用和本机资料库。
- **模块化设计**　资料库、资产档案、检索选材、查看检查与交付分工明确，由资料库统一管理写入。
- **统一业务核心**　桌面与 MCP 共用权限校验、任务管理、操作回执及适用的确认与撤销规则。
- **本机存储**　资产档案与检索索引保存在本机，基础功能可离线使用，无需部署专用数据库服务器。
- **独立进程与按需运行**　场景解析在独立进程中执行，本机推理组件按需启动，空闲时可释放资源。

[技术架构](PRODUCT.md#architecture)　·　[数据与隐私](guide/Privacy.md)　·　[备份与恢复](guide/Recovery.md)

<a name="open"></a>

## 开源

### 完整源码、独立构建与开源许可

拾景免费开源，面向个人创作者、独立开发者和专业制作团队。用户可以查看源码、理解软件的工作方式，自行构建并根据制作流程进行定制。

桌面应用、本机推理适配器与宿主插件在同一仓库中提供源码。原始资产由用户自行保管，资料库支持独立备份、迁移与恢复。

- **免费使用**　无需订阅或注册账号，基础功能无需安装 AI 模型。
- **完整源码**　提供桌面核心、检索适配器、Unreal Engine 插件及 Blender 插件的源代码。
- **商业使用与二次开发**　桌面核心与自研 Unreal Engine 插件采用 [Apache-2.0](LICENSE)，允许按许可进行商业使用、修改和再分发。
- **独立构建**　提供构建指南、依赖清单、第三方声明与发行文件校验工具。
- **许可透明**　Blender 插件采用 [GPL-3.0-or-later](integrations/Blender/scenetrove_bridge/COPYING)。品牌、第三方组件与可选模型另有[适用条款](TERMS.md)。

[完整源码 ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTrove-1.1.0-beta.1-Source.zip)　·　[构建指南](BUILD.md)　·　[UE 插件源码](integrations/UnrealEngine/SceneTroveBridge/README.md)　·　[Blender 插件源码](integrations/Blender/scenetrove_bridge/README.md)　·　[参与贡献](CONTRIBUTING.md)

[UE 5.9 源码包](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveBridge-UE5.9-Source.zip) · [Blender ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveBlender.zip)

---

<p align="center">
  <a href="https://github.com/sheeepa/SceneTrove/releases/tag/v1.1.0-beta.1"><strong>下载拾景与校验文件</strong></a>　·　<a href="PRODUCT.md">产品手册</a>　·　<a href="https://github.com/sheeepa/SceneTrove/issues/new/choose">问题反馈</a><br>
  <sub>从旧版切换时请先备份，再<a href="guide/Changes.md">全新安装</a>。Windows 可能提示未知发布者。</sub>
</p>
