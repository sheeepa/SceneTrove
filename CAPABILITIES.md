[拾景首页](README.md) · [产品手册](PRODUCT.md) · [快速开始](PRODUCT.md#start) · [兼容范围](guide/Compatibility.md) · [English](CAPABILITIES.en.md)

**1.1.0-beta.1 · 未签名预发行版**　拾景可以按已连接 UE 工程搜索，按 Alt+B 选中已有资产，也可以从内容浏览器返回资产或资产包。新增本地规则识别资产包、分项授权的 MCP 操作和工程搜索范围。建议解压到新目录并新建测试库，保留正式版和独立备份。

<a name="contents"></a>

# 拾景功能手册

Windows 1.1.0-beta.1 预发行版。选择领域查看操作、入口与条件。功能名称链接到对应的公开实现。

[建库与浏览](#library) · [资产包](#packs) · [档案整理](#records) · [精确筛选](#filters) · [智能检索](#search) · [跨库选材](#selection) · [图像与贴图](#images) · [三维检查](#models) · [关系与修订](#relations) · [质量检查](#checks) · [文件交付](#files) · [工程交付](#projects) · [宿主插件](#plugins) · [本机模型](#local-ai) · [AI 协作](#mcp) · [备份与迁移](#recovery) · [日常运行](#desktop)

<a name="library"></a>

## 建库与浏览

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[创建与打开](desktop/Avalonia/LibraryWindow.axaml.cs)** | 新建独立资料库，重开已有库，记住最近使用的位置。同一库只允许一个写入方。 | 启动窗口 › 新建 / 打开资料库 |
| **[原位链接](desktop/Avalonia/LibraryDialogs.cs)** | 直接使用已有目录，自动发现资产包、提取预览。分批扫描时，已登记的物件可先按名查找。 | 链接目录 |
| **[文件夹与 ZIP 收集](desktop/Avalonia/FileDialogs.cs)** | 选择或拖入文件、文件夹和 ZIP。预查体积、空间、相同内容、同名冲突和跳过项，换名后可再核对。逐件校验副本再入库。 | 收集文件 / 收集文件夹 · Ctrl+O |
| **[图库与目录树](desktop/Avalonia/StudioWindow.axaml.cs)** | 按资产包、来源目录、全部物件或收藏浏览。切到工程资源查看配套文件，前进、后退、刷新，调节缩略图大小。 | 图库侧栏 · F5 |
| **[多选与详情](desktop/Avalonia/StudioWindow.axaml.cs)** | 单击选中、双击或回车查看详情，方向键移动。Ctrl 加选、Shift 连选、多选模式、全选已加载项、清除选择。 | 图库 › 查看详情 |
| **[打开、复制与拖出](desktop/Avalonia/DesktopExchange.cs)** | 定位文件夹，用默认或指定应用打开受支持的图片与模型。可拖出或复制原件，也可只复制原名、路径、预览图或技术信息 JSON。 | 更多 › 打开与复制单件信息 · Ctrl+C |
| **[扫描与离线访问](desktop/Avalonia/LibraryDialogs.cs)** | 重扫、暂停、恢复、选择监听变更。素材盘断开时可查获准档案、看已有缩略图、改标签。取回原件前须核对原介质并重连。 | 来源与任务 |
| **[来源移除与找回](desktop/Avalonia/LibraryDialogs.cs)** | 解除链接、撤销离线访问，或先看受影响的文件、收藏和方案，再移除或找回来源登记。原件与选材记录保留。 | 来源与任务 / 跨库查找与归档 |

[返回目录](#contents)

<a name="packs"></a>

## 资产包

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[自动分包与拆合](desktop/Avalonia/LibraryDialogs.cs)** | 自动分包或合为一包，拆分、合并、改显示名，收起或显示包。可排除和恢复子目录，单独暂停包更新。 | 更多 › 分包管理 |
| **[主包归属](desktop/Avalonia/ProductDialogs.cs)** | 用固定选区或目录规则建主包。移动成员、整包合入、解散、改为散件或恢复跟随目录，支持撤回。 | 更多 › 主包与公共资料 |
| **[整包共享与单件例外](desktop/Avalonia/ProductDialogs.cs)** | 整包共享产品、作者、供应商、网址、获取日期、许可说明、描述、备注和标签。单件能排除或恢复标签，隐藏公共描述。 | 主包与公共资料 |

[返回目录](#contents)

<a name="records"></a>

## 档案整理

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[标签、评分与备注](desktop/Avalonia/OrganizationDialogs.cs)** | 维护展示名、分类、描述、层级标签、别名、评分、标记色和备注。可标记整件、部件、成组或未知。 | 整理 / 备注 |
| **[自定义属性](desktop/Avalonia/OrganizationDialogs.cs)** | 增加、修改或移除文本、枚举和数值字段，为数值指定单位，为枚举指定可选值。 | 整理 › 自定义字段 |
| **[批量编辑与撤回](desktop/Avalonia/OrganizationDialogs.cs)** | 一次编辑同库至多 128 件，预览前后差异，保留未指定字段。按修订核对，支持撤回上一批。 | 更多 › 整理 / 撤回上次整理 |
| **[分类与标签词表](desktop/Avalonia/TermDialogs.cs)** | 按使用数、路径或最近整理排序。搜索路径和别名，设标签色、改名、移动或合并分支，检查影响并撤销。支持词表 JSON 交换。 | 更多 › 分类与标签词表 |
| **[CSV / JSON 交换](desktop/Avalonia/SheetDialogs.cs)** | 导出 CSV 或 JSON，导入时映射列、跳过列或明确清空字段。按编号与修订核对，外来记录可在选区内按唯一原名匹配。 | 更多 › 整理资料交换 |
| **[来源与许可](desktop/Avalonia/RightsDialogs.cs)** | 登记购买来源、作者、许可版本和凭证依据。分开记录项目使用、制作或修复副本、再分发是否获准。登记本身不授予权利。 | 物件详情 › 来源与许可 |

[返回目录](#contents)

<a name="filters"></a>

## 精确筛选

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[名称、路径与标签](desktop/Avalonia/StudioWindow.axaml.cs)** | 按原名、相对路径、展示名、标签、别名、主分类或描述查找，查看命中依据。可取消查询、重置筛选，无需模型。 | 图库搜索框 · Ctrl+F |
| **[整件与部件](desktop/Avalonia/StudioWindow.axaml.cs)** | 区分静态网格、组合蓝图、三维模型和独立图片。可排除单独部件，限定当前资产包。 | 筛选 / 高级筛选 |
| **[主色与格式](desktop/Avalonia/AttributeFilters.cs)** | 查看可用属性、单位与缺值数量。按文件格式、主色筛选，主色取自可见像素或可核实的基础色贴图，与手工标记色分开。 | 筛选 › 主色与格式 |
| **[尺寸与单位换算](desktop/Avalonia/CollectionDialogs.cs)** | 分别判断宽、深、高，换算 mm、cm、m、in、ft。还可按三角面、材质槽数、断链数和自定义数值筛选。缺值单列。 | 更多 › 高级筛选 |
| **[组合与排除条件](desktop/Avalonia/CollectionDialogs.cs)** | 选择全部满足、任一满足或排除条件。支持分类分支、备注、收藏、评分、使用许可、整件状态和自定义文本。 | 高级筛选 › 添加条件 |
| **[智能集合](desktop/Avalonia/CollectionDialogs.cs)** | 保存常用条件，按当前授权重新求值，分看符合、待核、备选和不符合项。可只移除集合定义。 | 智能集合 |

[返回目录](#contents)

<a name="search"></a>

## 智能检索

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[中英文与图文联合检索](desktop/Avalonia/LibraryDialogs.cs)** · 模型 | 用中英文、单张 PNG / JPEG（不超过 8 MiB，每边最多 2048 像素）或两者组合检索。可选图、拖入搜索框、粘贴参考图或从物件详情查相似。参考图不会自动入库。 | 智能 › 图片按钮 · Ctrl+Shift+V |
| **[多视角与候选分组](desktop/Presentation/Smart.cs)** · 模型 | 区分准确项、相似备选、相关线索和待核项。查看来源预览或可用视角的命中依据，展开候选无需重新推理。允许无结果。 | 搜索结果 › 展开候选 |
| **[深搜与排除](desktop/Avalonia/StudioWindow.axaml.cs)** · 模型 | 明确选择后单次深搜，可填写排除描述，结果仍需复核。查询、授权和索引有效时，可返回上次智能结果。 | 搜索模式 › 深度 / 返回智能结果 |

智能检索需另备已核验的本机组件与兼容索引。未附模型权重或 Python 环境。

[返回目录](#contents)

<a name="selection"></a>

## 跨库选材

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[跨库搜索](desktop/Avalonia/ExchangeSearchScope.cs)** | 最多添加 8 个已关闭的外库，逐库勾选允许访问的包，可同时查当前库。只读合并、统一排序、分页，按库撤权或关窗结束访问。 | 更多 › 跨库查找与归档 |
| **[跨库去重与分页](desktop/Avalonia/ExchangeSearchResults.cs)** | 同名物件保留库和路径信息。同一物理原件的多库引用可折叠或展开。跨库图文检索要求各库有兼容索引，仍可切回名称模式。 | 跨库查找 › 展开同一原件的副本 |
| **[收藏与跨库选材篮](desktop/Avalonia/ExchangeBasket.cs)** | 收藏常用物件，把当前库和获准外库的候选加入同一选材篮，多选移出、清空本次可见成员，撤回支持的操作。 | 收藏 / 选材篮 · Ctrl+B / Ctrl+Z |
| **[固定集合与修订锁定](desktop/Avalonia/ExchangeBasket.cs)** | 把选材篮中的物件保存为固定集合。外库仅保存库、物件和当时的修订引用，重连后复核，版本变化时不自动换件。 | 跨库查找 › 选材篮与集合 |
| **[多件对比](desktop/Avalonia/SelectionDialogs.cs)** | 并排核对 2 至 4 件物件的尺寸、三角面和材质槽，缺失数据保留为未知。 | 图库多选 › 对比 |
| **[场景方案](desktop/Avalonia/SelectionDialogs.cs)** | 按场景保存确定项、备选、备注与选用理由，重新打开、调整选择，复核失效引用。 | 保存方案 / 场景方案 |

[返回目录](#contents)

<a name="images"></a>

## 图像与贴图

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[图片与 HDR / EXR](desktop/Avalonia/TextureWindow.axaml.cs)** | 看原图与预览，核对像素尺寸、位深、透明度与颜色信息。覆盖常见 PNG、JPEG、TGA、Radiance HDR 和部分扫描线 EXR。 | 物件详情 / 贴图检查 |
| **[RGBA 取样与曝光](desktop/Avalonia/TextureWindow.axaml.cs)** | 分看 RGBA，悬停读取原始通道值。可切换颜色解读，浮点图可补偿显示曝光，读数不随显示变化。 | 通道与材质预览 › 查看通道 |
| **[材质球、平铺、法线与 ORM](desktop/Avalonia/TextureWindow.axaml.cs)** | 切换平面与材质球，平铺检查接缝。解读切线法线、反转绿色通道，拆看 ORM 的遮蔽、粗糙度和金属度。 | 通道与材质预览 › 投影与平铺 |

[返回目录](#contents)

<a name="models"></a>

## 三维检查

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[静态模型交互查看](desktop/Avalonia/ViewerWindow.axaml.cs)** | 旋转、平移、缩放、复位，切正面、背面和顶面。支持静态 OBJ、glTF、GLB 和部分 FBX 7.x，设备不可用时退回静图。 | 物件详情 › 三维查看 |
| **[白模、线框、法线与 UV](desktop/Avalonia/ViewerWindow.axaml.cs)** | 在材质、白模、线框、面法线和 UV 棋盘间切换。查实测尺寸、单位、三角面、去重顶点位置、材质槽和外部贴图。 | 三维查看 · 数字键 1–5 |
| **[材质槽、灯光与 PBR](desktop/Avalonia/ViewerWindow.axaml.cs)** | 隔离查看材质槽，切换柔光棚、日光和傍晚。符合条件的不透明 glTF / GLB 可使用 PBR 视口。 | 三维查看 › 灯光 / 材质槽 |
| **[自定义封面](desktop/Avalonia/ViewerWindow.axaml.cs)** | 把当前模型视角保存为图库封面，随时恢复默认。手选封面不替代模型的检索视角。 | 三维查看 › 用当前视角作封面 |

[返回目录](#contents)

<a name="relations"></a>

## 关系与修订

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[同件折叠与多格式关联](desktop/Avalonia/RelationVersions.cs)** | 人工确认同一物件、其他格式表示、另一版本或衍生件。折叠匹配的表示、指定首选、忽略建议、解除或撤销关联。 | 依赖与版本 › 版本与比较 |
| **[共享依赖与反查](desktop/Avalonia/RelationGraph.cs)** | 沿上下游检查直接和间接引用，识别共享文件、缺失项、离线项与循环。可从贴图反查已知使用者。 | 依赖与版本 › 依赖图 |
| **[断链修复](desktop/Avalonia/RelationRepairs.cs)** | 逐项选择缺失文件的候选，核对同名歧义、处理权和写入计划。符合条件的 OBJ 或外置 glTF 可生成独立修复副本，原件不变。 | 依赖与版本 › 修复断链 |
| **[修复副本管理](desktop/Avalonia/RelationRepairs.cs)** | 查看本次修订的副本记录，中断后按回执重新核对。符合条件时可撤回到保留区或恢复。 | 依赖与版本 › 副本记录 |
| **[文件与修订差异](desktop/Avalonia/RelationVersions.cs)** | 按原名或相对路径找候选，对照历史修订、格式、尺寸、材质、摘要、大小、贴图和依赖，区分主文件相同但依赖不同的情况。 | 依赖与版本 › 版本与比较 |
| **[方案与工程使用记录](desktop/Avalonia/RelationVersions.cs)** | 追踪资产在哪些方案中被选用或列为备选，查看已核实的工程历史。记录代表上一次核实结果。 | 版本与比较 › 已知使用位置 |

[返回目录](#contents)

<a name="checks"></a>

## 质量检查

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[选材体检](desktop/Avalonia/EvidenceDialogs.cs)** | 核对整件状态、尺寸、面数、材质槽、依赖和使用许可。区分符合、待核对、备选、排除和失效引用，外观排除需看图确认。 | 更多 › 选材体检 |
| **[自定义检查预设](desktop/Avalonia/QualityDialogs.cs)** | 新建、复制、修改、导入和导出纯数据规则，设单位、上下限和必填项。可启停、移除或设为默认，支持 JSON 和.stcheck 导入。 | 更多 › 自定义检查 / 规格检查 |
| **[单件检查与批量报告](desktop/Avalonia/QualityDialogs.cs)** | 单件逐条查看读数、范围和状态，批量检查选区并预览、导出 JSON 报告，读数不全时标记未知。 | 规格检查 / 批量检查与导出 |

[返回目录](#contents)

<a name="files"></a>

## 文件交付

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[原件与依赖导出](desktop/Avalonia/FileDialogs.cs)** | 可只导出原件，或带上已获准的配套依赖。预查目标、同名项、空间和复制许可，确认后写入新目录并核验。 | 导出文件 · Ctrl+E |
| **[文件记录与恢复](desktop/Avalonia/FileDialogs.cs)** | 区分已核对、待登记和未完成的批次。按原记录复核目标副本，继续符合条件的登记，避免重复复制。 | 更多 › 文件记录与恢复 |
| **[归档与还原](desktop/Avalonia/ExchangeDialogs.cs)** | 按所选文件和依赖生成本地归档，核对清单，在新目录独立恢复文件。恢复不会自动链接或授予使用权。 | 跨库查找与归档 › 归档 / 恢复 |

[返回目录](#contents)

<a name="projects"></a>

## 工程交付

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[工程预查](desktop/Avalonia/ProjectDialogs.cs)** | 指定模拟目标、版本、相对目录与挂载条件，检查版本、依赖、许可、目标冲突及默认规格，列出新增、复用和受阻项，查看计划 JSON。 | 工程交付与使用记录 › 离线预查 |
| **[离线演练](desktop/Avalonia/ProjectHistory.cs)** · 演练 | 试算交付、查看模拟记录、按原操作核对、预览撤回和回库清单。只写演练记录，不导入真实工程。 | 离线预查或模拟 / 模拟交付记录 |
| **[指定工程连接与发送](desktop/Avalonia/ConnectedProjects.cs)** · 插件 | 生成宿主归档，或与指定工程核对交换目录和连接码，按清单发送。断线后对账，导入仍需在宿主内确认。 | 工程交付与使用记录 › 发送到已连接的工程 |
| **[重开核实与回执](desktop/Avalonia/HostDialogs.cs)** · 插件 | 保存后重开工程，校验并登记相同操作的接收回执，核对新增、复用和使用历史。可按原操作号核实中断结果。 | 工程交付与使用记录 › 核实重开回执 |

离线模拟，不代表真实宿主导入成功。

需单独配置对应插件。发送文件后，仍须在宿主内确认。

[返回目录](#contents)

<a name="plugins"></a>

## 宿主插件

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[UE 静态资产](integrations/UnrealEngine/SceneTroveBridge/Source/SceneTroveBridge/Private/SceneTroveBridge.cpp)** · UE | 接收单材质槽静态 FBX 和 PNG，保存网格、材质及贴图，定位到内容浏览器，重开核实并将选中网格及配套文件送回库。 | UE 5.9.0 · Receive / Verify / Return |
| **[UE 原生包迁入与回库](integrations/UnrealEngine/SceneTroveBridge/Source/SceneTroveBridge/Private/NativePackages.h)** · UE | 按已确认依赖或整组迁入受支持的静态网格、材质与 Texture2D，保留挂载关系。核对复用、冲突和后续引用，支持选中网格批量回库。 | UE 内容浏览器 › 添加到拾景 |
| **[Blender 往返](integrations/Blender/scenetrove_bridge/__init__.py)** · Blender | 收取单网格静态 GLB 或 PNG，保存资产数据块，重开核实、定位、复用、选中回库。仅撤回本批新增、未改且无引用的对象。 | Blender 5.2.3 LTS · 拾景扩展 |

限 Win64 UE 5.9.0 CL 61469031 已核实场景。插件需自行编译，未提供任意工程的一键还原。

限 Windows Blender 5.2.3 LTS 独立测试文件。验证以后台数据操作为主，未认证跨版本或全部菜单。

[返回目录](#contents)

<a name="local-ai"></a>

## 本机模型

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[组件核验与复用](desktop/Avalonia/ModelDialogs.cs)** · 模型 | 按许可导入兼容 .stpack 或 .stmodel，核验匹配的本地权重目录，只读复用已安装组件。可独立启停，智能检索需完整的 EmbeddingGemma 2 组件。 | 更多 › 离线模型 |
| **[增量索引与断点续建](desktop/Avalonia/ModelDialogs.cs)** · 模型 | 选择索引配置，手动建立或继续，按需启用来源更新后的增量建库。检查覆盖和进度，暂停、取消、按检查点恢复或重试。 | 离线模型 / 来源与任务 |
| **[索引切换与回退](desktop/Avalonia/ModelDialogs.cs)** · 模型 | 核验输入与权限后切换新索引。能核实上一代时可回退模型与索引，不混用不同编码空间。停用后保留索引和人工记录。 | 离线模型 › 当前索引 / 上一代 |
| **[UE 运行时的 CPU 查询](desktop/Avalonia/ModelDialogs.cs)** · 模型 | 按需启动和释放空闲推理进程。单个空闲 UE 编辑器打开时可单独允许本次会话的前台 CPU 检索，随时撤权。资源不足时仍能按名查找。 | 离线模型 › 允许在当前 UE 打开时用 CPU 查找 |
| **[历史建议复核](desktop/Avalonia/OrganizationDialogs.cs)** · 受限 | 已有名称、描述和标签建议可逐件采纳、驳回或保留，由人决定。当前版停用新图片描述生成和独显建库。 | 更多 › AI 整理建议 |

智能检索需另备已核验的本机组件与兼容索引。未附模型权重或 Python 环境。

限复核已有建议。图片描述与独显建库在本版停用。

[返回目录](#contents)

<a name="mcp"></a>

## AI 协作

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[MCP 配对与权限预设](desktop/Avalonia/AccessDialogs.cs)** · MCP | 默认关闭。核对配对码，选择包和只读、整理、交付、完整操作四种预设或自定义权限。可撤销单一连接或全部关闭。 | AI 访问 › 连接与授权 |
| **[工具发现与预览授权](desktop/Mcp/ToolCatalog.cs)** · MCP | 发现当前可用工具，分页查包、物件、筛选依据、依赖和已核实的使用记录。缩略图和匹配视角预览须另行批准。 | AI 访问 › 选择可见范围 |
| **[指定图片与两库查询](desktop/Avalonia/AccessDialogs.cs)** · MCP | 单独授权参考图、深搜或第二个库。两库对比只读，限定选定包，独立于桌面跨库查找的授权。 | AI 访问 › 指定参考图 / 两库查询 |
| **[整理与选材委托](desktop/Avalonia/AccessDialogs.cs)** · MCP | 按授权改展示名、加标签、管理主包、确认物件关系、调整选材篮或保存集合。先看计划，按请求核对状态或撤回支持的变更。 | AI 访问 › 自定义权限 |
| **[原件单独授权](desktop/Avalonia/AccessDialogs.cs)** · MCP | 针对选定修订单独批准本机路径或原件内容。预览权不含原件，撤权不能收回已经交出的信息。 | AI 访问 › 仅批准此项 |
| **[单次委托与重试](desktop/Mcp/ToolCatalog.cs)** · MCP | 批准表格、词表、检查报告、诊断、备份、迁移或交付计划。全库索引管理须另授全部分组。重连核实身份，按原操作查回执，助手不能自行提权或代替宿主确认。 | AI 访问 / 对应任务的委托确认 |

默认关闭。桌面逐项授权，外部客户端可能转发已获准的数据。

[返回目录](#contents)

<a name="recovery"></a>

## 备份与迁移

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[手动与每日备份](desktop/Avalonia/LibraryDialogs.cs)** | 立即备份到库内或独立位置。每天首次变更后自动备份，可保留 1 至 90 份或关闭。快照不包含全部原始素材。 | 更多 › 备份资料库 |
| **[升级与旧库迁移](desktop/Avalonia/MigrationDialogs.cs)** | 格式 1–3 先核验快照再升级到格式 4。可把 beta.15 旧库或备份迁至新位置，复查未转换记录、许可和来源。 | 启动窗口 › 迁移或恢复 |
| **[迁移 ZIP](desktop/Avalonia/ExchangeDialogs.cs)** | 生成包含完整快照和所选文件的迁移 ZIP，核对未包含清单与 SHA-256。压缩包未加密，未选原件需要另存。 | 跨库查找与归档 › 资料库迁移 ZIP |
| **[独立恢复](desktop/Avalonia/MigrationDialogs.cs)** | 从快照或迁移 ZIP 恢复到新位置，核验内容、重新批准来源并重建索引。回退用匹配旧程序和升级前快照。 | 启动窗口 › 迁移或恢复 |

[返回目录](#contents)

<a name="desktop"></a>

## 日常运行

| 功能 | 具体操作 | 从哪里进入 |
| :--- | :--- | :--- |
| **[后台暂停、取消与重试](desktop/Avalonia/TaskControls.cs)** | 查看进行中、等待、暂停和失败的任务，暂停后台或只暂停 AI 索引，继续扫描、重试索引或取消支持的任务。 | 来源与任务 |
| **[缓存、托盘与退出](desktop/Avalonia/TaskControls.cs)** | 切换节能、均衡、高性能扫描节奏。设预览缓存上限并释放空闲预览。可收起到托盘查看进度、暂停或继续，退出前核对未完成任务。 | 来源与任务 / 收起到托盘 |
| **[文件校验与诊断](desktop/Avalonia/VersionDialogs.cs)** | 查看版本、运行环境、数据目录和库格式，核对程序与指南文件，预览并保存本机诊断信息。 | 更多 › 版本与恢复 |
| **[中英文与快捷键](desktop/Avalonia/StudioWindow.axaml.cs)** | 中英文切换，查看操作帮助与快捷键，使用键盘导航、刷新、返回或关闭提示。 | 更多 › 语言 / 帮助与快捷键 |

[返回目录](#contents)
