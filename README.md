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
  <a href="QUICKSTART.md">快速开始</a>　·　<a href="#compare">35 款工具对比</a>　·　<a href="#design">设计思想</a>　·　<a href="#features">完整功能表</a>　·　<a href="#architecture">技术架构</a>　·　
  <a href="README.en.md">English</a>
</p>

![拾景的本地图库。左侧按资产包和目录浏览，中间挑选道具，右侧查看原图、属性和取回操作](media/gallery-zh.png)

<a name="compare"></a>

## 拾景与 34 款工具横评 · 01　资产管理与制作

✅ 已确认　 ✅⁺ 需组件、套餐或额外配置　 ❌ 明确受限　 — 未核实或不适用

**横看各家是否支持，竖看 ⭐ 拾景的进阶用法。** 勾叉对应左侧功能。拾景列另列具体做法，点击符号或短语可查依据。

| 功能 | [⭐ 拾景](guide/Compatibility.md) | [Connecter](https://connecterapp.com/) | [Eagle](https://en.eagle.cool/) | [Kstudio PM](https://3d-kstudio.com/product/project-manager/) | [Anchorpoint](https://www.anchorpoint.app/) | [P4 DAM](https://www.perforce.com/products/p4/p4-dam) | [Unity AM](https://docs.unity.com/en-us/asset-manager/basic-concepts) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| 免费商用¹ | [✅](TERMS.md) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/10943377974930-Free-vs-Paid) | [❌](https://en.eagle.cool/support/article/eagle-pricing) | [❌](https://3d-kstudio.com/faq/whats-the-difference-between-the-demo-and-the-full-version/) | [❌](https://www.anchorpoint.app/pricing) | [❌](https://www.perforce.com/products/p4/pricing) | [✅⁺](https://docs.unity.com/en-us/cloud/asset-manager/asset-manager-licensing) |
| 独立于 DCC 与引擎 | [✅](guide/Compatibility.md) | [✅](https://connecterapp.com/) | [✅](https://en.eagle.cool/) | [❌](https://3d-kstudio.com/faq/which-3d-programs-are-supported/) | [✅](https://docs.anchorpoint.app/assets/browser/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/get-started) |
| 首次启用与建库可离线 | [✅](guide/Compatibility.md) | — | [❌](https://en.eagle.cool/support/article/can-i-use-eagle-without-an-internet-connection) | [❌](https://3d-kstudio.com/faq/how-do-i-transfer-my-license-to-the-another-computer/) | [❌](https://docs.anchorpoint.app/getting-started/faq/) | — | [❌](https://docs.unity.com/en-us/asset-manager/get-started) |
| 建库无需服务器 | [✅](guide/Privacy.md) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/10943377974930-Free-vs-Paid) | [✅](https://en.eagle.cool/support/article/why-does-eagle-use-a-centralized-library-structure) | [✅](https://3d-kstudio.com/product/project-manager/) | [❌](https://docs.anchorpoint.app/getting-started/faq/) | [❌](https://www.perforce.com/products/p4/p4-dam) | [❌](https://docs.unity.com/en-us/asset-manager/get-started) |
| 本机原目录直接建库 | [✅](guide/Privacy.md)<br>[同件多格式折叠](desktop/Modules/Relations/Application/ManualLinks.cs) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/22574416824722-Adding-Folders-to-Connecter) | [❌](https://en.eagle.cool/support/article/why-does-eagle-use-a-centralized-library-structure) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://docs.anchorpoint.app/assets/browser/) | [❌](https://help.perforce.com/helix-core/helix-dam/current/content/HTH-Admin/DAM/choosing-how-store-helix-dam-assets.html) | [❌](https://docs.unity.com/en-us/asset-manager/single-asset) |
| 标签或分类管理 | [✅](guide/Guide.zh.md)<br>[整包共享，单件例外](desktop/Modules/Catalog) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/11916717807762-Tags) | [✅](https://en.eagle.cool/) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://www.anchorpoint.app/pricing) | [✅](https://help.perforce.com/helix-core/helix-dam/2026.3.0/Content/HelixDAM-User/searching-for-assets.html) | [✅](https://docs.unity.com/en-us/asset-manager/basic-concepts) |
| 名称或属性检索 | [✅](guide/Guide.zh.md)<br>[按毫米筛，缺值待核](desktop/Modules/Search/Domain/ConditionEvidence.cs) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/12981713976466-Overview-of-the-Search-and-Filtering-Functionalities) | [✅](https://en.eagle.cool/) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://www.anchorpoint.app/pricing) | [✅](https://help.perforce.com/helix-core/helix-dam/2026.3.0/Content/HelixDAM-User/searching-for-assets.html) | [✅](https://docs.unity3d.com/Packages/com.unity.asset-manager-for-unity@1.0/manual/index.html) |
| 批量改名、字段或标签 | [✅](guide/Guide.zh.md)<br>[预查差异，按批撤回](guide/Guide.zh.md) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/11916717807762-Tags) | [✅⁺](https://en.eagle.cool/blog/post/eagle-plugin-mcp-skill) | [✅](https://3d-kstudio.com/forum/project-manager-support/batch-manage-asset-files/) | — | [✅](https://help.perforce.com/helix-core/helix-dam/current/content/HelixDAM-User/add-tags-to-assets-in-collections.html) | [✅](https://docs.unity.com/en-us/asset-manager/bulk-metadata-editing) |
| 按颜色查找 | [✅](guide/Guide.zh.md)<br>[主色与尺寸组合](guide/Guide.zh.md) | — | [✅](https://en.eagle.cool/) | [✅](https://3d-kstudio.com/product/project-manager/) | — | — | — |
| **参考图找相似资产** | [✅⁺](guide/Notices/Consent.md)<br>[参考图＋文字同查](desktop/Modules/Search) | — | [✅⁺](https://en.eagle.cool/support/article/ai-search) | [✅](https://3d-kstudio.com/product/project-manager/) | — | — | — |
| 自然语言搜资产 | [✅⁺](guide/Notices/Consent.md)<br>[跨库搜中英文](desktop/Modules/Search) | — | [✅⁺](https://en.eagle.cool/support/article/ai-search) | [✅](https://3d-kstudio.com/product/project-manager/) | — | — | — |
| 所列 AI 方案可本机运行² | [✅⁺](guide/Notices/Consent.md)<br>[按需深搜](guide/Notices/Consent.md) | [✅⁺](https://connecterapp.com/8-3-landing-page) | [✅⁺](https://en.eagle.cool/support/article/ai-search) | [✅](https://3d-kstudio.com/product/project-manager/) | [❌](https://docs.anchorpoint.app/assets/ai-tagging/) | — | — |
| 3D 预览或缩略图 | [✅](guide/Compatibility.md) | [✅](https://connecterapp.com/subscriptions) | [✅](https://en.eagle.cool/support/article/supported-3d-file-formats-for-thumbnail-preview-what-about-3ds-max-and-maya) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://docs.anchorpoint.app/assets/browser/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/preview-generation-3d-model) |
| 交互式三维查看 | [✅](guide/Compatibility.md)<br>[按材质槽检查](guide/Guide.zh.md) | [✅](https://connecterapp.com/subscriptions) | [✅⁺](https://community-en.eagle.cool/plugin/d3fefc3d-31e3-40d7-aad5-67c18bbee57f) | [✅](https://3d-kstudio.com/product/project-manager/) | [✅](https://docs.anchorpoint.app/lore/reviews/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/asset-manager-collaboration/viewer-ui-ref) |
| 三维线框视图 | [✅](guide/Guide.zh.md)<br>[白模与线框切换](guide/Guide.zh.md) | — | [✅⁺](https://community-en.eagle.cool/plugin/d3fefc3d-31e3-40d7-aad5-67c18bbee57f) | — | [✅](https://docs.anchorpoint.app/lore/reviews/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/asset-manager-collaboration/viewer-ui-ref) |
| 法线或 UV 检查 | [✅](guide/Guide.zh.md)<br>[面法线＋UV 棋盘](guide/Guide.zh.md) | — | — | — | [✅](https://docs.anchorpoint.app/lore/reviews/) | — | [✅](https://docs.unity.com/en-us/asset-manager/asset-manager-collaboration/material-channels) |
| 贴图平铺检查 | [✅](guide/Guide.zh.md)<br>[分通道查接缝](guide/Guide.zh.md) | [✅](https://connecterapp.com/subscriptions) | — | — | — | — | — |
| 外部引用或依赖管理 | [✅](desktop/Modules/Relations)<br>[模型 → 材质 → 贴图](desktop/Modules/Relations) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/39457986207890-External-References-View) | — | [✅](https://3d-kstudio.com/product/project-manager/) | — | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/asset-dependencies) |
| **识别缺失的外部文件** | [✅](desktop/Modules/Relations)<br>[交付前选材体检](guide/Guide.zh.md) | [✅](https://designconnected.zendesk.com/hc/en-us/articles/39457986207890-External-References-View) | — | [✅](https://3d-kstudio.com/faq/how-find-material-object-with-missing-texture-map/) | — | [✅⁺](https://help.perforce.com/helix-core/helix-dam/2026.1.0/Content/HelixDAM-User/auto-identify-referenced-assets.html) | — |
| **从依赖反查使用者** | [✅](desktop/Modules/Relations)<br>[查共享贴图影响范围](desktop/Modules/Relations) | — | — | [✅](https://3d-kstudio.com/faq/how-find-material-object-with-missing-texture-map/) | — | — | [✅](https://docs.unity.com/en-us/asset-manager/dependency-viewer) |
| **打包或下载依赖** | [✅](guide/Guide.zh.md)<br>[随件带出，查重名](guide/Guide.zh.md) | [✅⁺](https://connecterapp.com/unreal-engine-integration) | — | [✅](https://3d-kstudio.com/faq/batch-archive-3d-files/) | — | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/whats-new) |
| **版本记录或修订对比** | [✅](desktop/Modules/Relations/Application/VersionComparison.cs)<br>[跨库选材锁定修订](desktop/Modules/Selection/Application/CollectionRules.cs) | [✅⁺](https://designconnected.zendesk.com/hc/en-us/articles/10902795121426-Adding-Asset-Versions-to-the-Version-Control) | — | — | [✅](https://docs.anchorpoint.app/lore/reviews/) | [✅](https://www.perforce.com/products/p4/p4-dam) | [✅](https://docs.unity.com/en-us/asset-manager/basic-concepts) |
| **直接接入 Unreal Engine** | [✅⁺](guide/UE.md)<br>[选中工程资产回库](guide/UE.md) | [✅⁺](https://connecterapp.com/unreal-engine-integration) | — | — | [✅⁺](https://docs.anchorpoint.app/integrations/unreal/) | — | — |
| **可获取的 Blender 集成** | [✅⁺](guide/Blender.md)<br>[撤回时保护复用项](guide/Blender.md) | [✅⁺](https://wf.connecterapp.com/blender-integration) | — | — | — | [❌](https://help.perforce.com/helix-core/landing/helix-dam/index.html) | [✅⁺](https://docs.unity.com/en-us/asset-manager/blender/integration-blender) |
| **MCP 客户端接入** | [✅⁺](guide/MCP.md)<br>[路径与原件分权](guide/MCP.md) | [✅⁺](https://connecterapp.com/8-3-landing-page) | [✅⁺](https://en.eagle.cool/blog/post/eagle-plugin-mcp-skill) | — | — | [✅⁺](https://help.perforce.com/helix-core/helix-dam/current/Content/HTH-Admin/DAM/configure-p4dam-to-p4-mcp.html) | — |
| **通过 MCP 修改标签** | [✅⁺](guide/MCP.md)<br>[逐连接撤权与操作撤销](guide/MCP.md) | — | [✅⁺](https://en.eagle.cool/blog/post/eagle-plugin-mcp-skill) | — | — | [✅⁺](https://help.perforce.com/helix-core/helix-dam/current/Content/HTH-Admin/DAM/configure-p4dam-to-p4-mcp.html) | — |
| 主程序开源³ | [✅](LICENSE) | [❌](https://designconnected.zendesk.com/hc/en-us/articles/23371823807122-Connecter-Desktop-App-and-Connecter-Suite-End-User-License-Agreement-EULA) | [❌](https://en.eagle.cool/eula) | [❌](https://3d-kstudio.com/support/license-terms/) | [❌](https://www.anchorpoint.app/policies/eula) | — | [❌](https://unity.com/legal/terms-of-service) |
| 团队 Git 文件锁 | [❌](guide/Compatibility.md) | — | — | — | [✅⁺](https://www.anchorpoint.app/pricing) | — | — |
| 动画或视频逐帧查看 | [❌](guide/Compatibility.md) | — | [✅](https://en.eagle.cool/support/article/video-player) | — | [✅](https://docs.anchorpoint.app/lore/reviews/) | [✅](https://www.perforce.com/products/p4/p4-dam) | — |

¹ 免费商用只计非试用方案。Connecter 提供个人工作区，Unity AM 受[方案资格](https://unity.com/products)和用量限制。Anchorpoint 免费层限非商业用途，P4 DAM 在 P4 Scale 中另收费。Kstudio PM 指 3ds Max 的 Project Manager，Unity AM 指 Unity Cloud Asset Manager。

² 按链接所示方案比较。Connecter 8.3 可本机标注，Anchorpoint 的标注动作调用 OpenAI。Eagle 线框已核实到 VRM 扩展。P4 DAM 缺件检测需 P4 Render 2025.4 以上版本。[Blender 操作页](https://help.perforce.com/helix-core/helix-dam/current/Content/HelixDAM-User/integrating-with-Blender-using.html)仍在，[原插件已停止提供](https://help.perforce.com/helix-core/landing/helix-dam/index.html)。

³ 开源看主程序的修改与再分发许可，单独开放插件或允许查看源码不计。[继续看其余 28 款](#more-tools) · [拾景的四组招牌能力](#highlights)

<a name="design"></a>

## 设计思想 · 让资产库记住每一次选择

**把模型从项目里拿走很容易。半年后，你还能说清它为什么在这里吗？** 当时选了哪个版本？哪几张贴图是共用的？只改一张木纹图，会影响柜子、书桌，还是整个房间？

拾景围绕这几个问题做了三个决定。

- **以物件为中心，文件保留原位。** 一把椅子可以有 FBX、GLB 和多张贴图。你可以确认哪些文件代表同一件物品，指定首选表示，也能随时解除关联。图库可以折叠，交付时仍能选定具体文件。
- **让 AI 提名，让证据决定。** 一张图可以帮你找到相似的椅子。它能不能放进场景，要看模型的实际尺寸。缺单位就标为待核，缺贴图就列出来。没有合格结果时，允许交白卷。
- **每次交付都要能回头查。** 选材时留下版本和理由，写入前核对依赖与权限，交付后保留回执。连接中断时先查原操作。有人已经改过的文件，撤回时要保护。

<a name="highlights"></a>

## 关键亮点 · 拾景的独特组合

**原位建库 × 本机图文检索 × 三维依赖反查 × UE 与 Blender 回库 × 可撤权的 MCP × 开源桌面**

按本页列出的公开资料，只有拾景的这六项能力全部得到核实。其他工具也擅长其中的单项，拾景把它们串成了下面四条工作流。

| 你要解决的事 | 拾景如何把功能串起来 |
| --- | --- |
| **01　给一个场景选齐资产** | 从多个获准资料库挑选，把确定项和备选放进同一方案。外库只存引用和当时的修订。原件换了，旧方案会要求复核，避免悄悄换成新版。 |
| **02　查清一张贴图的影响范围** | 从模型顺查材质与外部贴图，再从贴图反查已知使用者。把共享文件、缺件与修订差异放在一起核对。只显示当前授权下已确认的关系。 |
| **03　让 AI 选材，原件仍由你掌握** | 只开放两个包，让助手按图和尺寸找候选。允许检索不等于允许读取原件或真实路径。每个连接独立授权、随时撤销。[查看 MCP 权限](guide/MCP.md) |
| **04　把工程成果带回下一次创作** | 从资料库向 [UE](guide/UE.md) 或 [Blender](guide/Blender.md) 交付，重开后核实接收和复用结果。再将选中的工程资产回收到库里。只对符合条件的本批新增项执行撤回。 |

**你的资产，始终由你决定怎么用。** 基础检索、检查与原件取回不依赖 AI。用现有文件夹就能开始，原件不必上传。智能模式、宿主插件和 MCP 的启用条件见[功能全览](#features)。

<a name="more-tools"></a>

## 再看 28 款工具，按工作场景选

✅ 已确认 · ✅⁺ 有条件 · ❌ 明确受限 · — 未核实或不适用。

### 02　引擎、DCC 与场景检索

| 功能 | [⭐ 拾景](guide/Compatibility.md) | [UE Content Browser](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | [Blender Asset Browser](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [Polygonflow Dash](https://www.polygonflow.io/) | [USD Search](https://github.com/NVIDIA-Omniverse/usd-search) |
| :--- | :---: | :---: | :---: | :---: | :---: |
| 无需启动宿主即可查找 | [✅](guide/Guide.zh.md) | [❌](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | [❌](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [❌](https://www.polygonflow.io/documentation/getting-started/quickstart) | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| 标签或集合 | [✅](guide/Guide.zh.md) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | [✅](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [✅](https://www.polygonflow.io/) | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| 本机或服务端 AI 检索与标注 | [✅⁺](guide/Notices/Consent.md) | [✅⁺](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | — | [✅](https://www.polygonflow.io/) | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| 按参考图检索 | [✅⁺](guide/Notices/Consent.md) | — | — | — | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| 查看几何尺寸或包围盒 | [✅](guide/Guide.zh.md) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/static-mesh-editor-ui-in-unreal-engine) | [✅⁺](https://docs.blender.org/manual/en/2.80/scene_layout/object/properties/transforms.html) | — | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| 模型或场景预览 | [✅](guide/Compatibility.md) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/static-mesh-editor-ui-in-unreal-engine) | [✅](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [✅](https://www.polygonflow.io/) | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |
| 依赖查看或随件带入 | [✅](desktop/Modules/Relations) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/reference-viewer-in-unreal-engine) | [✅](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | [✅](https://www.polygonflow.io/documentation/advanced/release-notes/dash-1.7.0) | [✅⁺](https://github.com/NVIDIA-Omniverse/usd-search) |
| 修订差异对比 | [✅](desktop/Modules/Relations/Application/VersionComparison.cs) | [✅⁺](https://dev.epicgames.com/documentation/unreal-engine/ue-diff-tool-in-unreal-engine) | — | — | — |
| 原生 UE 资产跨工程复用 | [✅⁺](guide/UE.md) | [✅](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | — | [✅⁺](https://www.polygonflow.io/documentation/how-it-works/centralized-asset-browser) | — |
| MCP 接入 | [✅⁺](guide/MCP.md) | [✅⁺](https://dev.epicgames.com/documentation/unreal-engine/unreal-mcp-in-unreal-editor) | — | — | — |
| 开源实现 | [✅](LICENSE) | [❌](https://www.unrealengine.com/eula/unrealengine) | [✅](https://github.com/blender/blender/blob/main/COPYING) | — | [✅](https://github.com/NVIDIA-Omniverse/usd-search) |

### 03　设计素材与参考图库

| 功能 | [⭐ 拾景](guide/Compatibility.md) | [Billfish](https://www.billfish.cn/) | [Pixcall](https://pixcall.com/) | [Bridge](https://www.adobe.com/products/bridge.html) | [PureRef](https://www.pureref.com/handbook/features/) | [Allusion](https://github.com/allusion-app/Allusion) | [TagStudio](https://github.com/TagStudioDev/TagStudio) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| 标签或分组 | [✅](guide/Guide.zh.md) | [✅](https://www.billfish.cn/) | [✅](https://pixcall.com/) | [✅](https://www.adobe.com/products/bridge.html) | [✅](https://www.pureref.com/handbook/features/) | [✅](https://allusion-app.github.io/) | [✅](https://github.com/TagStudioDev/TagStudio) |
| 按元数据筛选 | [✅](guide/Guide.zh.md) | [✅](https://www.billfish.cn/product) | [✅](https://pixcall.com/) | [✅](https://www.adobe.com/products/bridge.html) | — | [✅](https://allusion-app.github.io/) | [✅](https://github.com/TagStudioDev/TagStudio) |
| 按颜色查找 | [✅](guide/Guide.zh.md) | [✅](https://www.billfish.cn/product) | [✅](https://pixcall.com/) | — | — | — | — |
| 找相似图或视觉查重 | [✅⁺](guide/Notices/Consent.md) | [✅](https://www.billfish.cn/) | [✅⁺](https://docs.pixcall.com/docs/desktop-client/file-deduplication) | — | — | — | — |
| 三维格式预览 | [✅](guide/Compatibility.md) | — | [✅⁺](https://pixcall.com/) | — | — | — | [✅](https://github.com/TagStudioDev/TagStudio) |
| 原位引用文件或文件夹 | [✅](guide/Privacy.md) | [✅](https://www.billfish.cn/help/suoyinsucai) | [✅](https://docs.pixcall.com/docs/files-folders/library) | [✅](https://www.adobe.com/products/bridge.html) | [✅⁺](https://www.pureref.com/handbook/images/) | [✅](https://allusion-app.github.io/) | [✅](https://docs.tagstud.io/libraries/) |
| 无需厂商账号即可开始 | [✅](guide/Compatibility.md) | — | [✅](https://docs.pixcall.com/docs/files-folders/library) | [❌](https://helpx.adobe.com/bridge/desktop/get-started/technical-requirements.html) | — | — | — |
| 云端多设备同步 | [❌](guide/Privacy.md) | — | [✅⁺](https://pixcall.com/) | — | — | — | — |
| 自由画布排版 | [❌](guide/Guide.zh.md) | — | — | — | [✅](https://www.pureref.com/handbook/features/) | — | — |
| 主程序开源 | [✅](LICENSE) | — | — | [❌](https://www.adobe.com/legal/terms.html) | [❌](https://pureref.com/license.php) | [✅](https://github.com/allusion-app/Allusion) | [✅](https://github.com/TagStudioDev/TagStudio) |

### 04　摄影、个人图库与自托管

| 功能 | [⭐ 拾景](guide/Compatibility.md) | [digiKam](https://www.digikam.org/about/) | [XnView MP](https://www.xnview.com/en/xnviewmp/) | [Lightroom](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | [Immich](https://github.com/immich-app/immich) | [PhotoPrism](https://www.photoprism.app/features) | [Synology Photos](https://www.synology.com/en-global/dsm/feature/photos) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| 相册、集合或分组 | [✅](guide/Guide.zh.md) | [✅](https://www.digikam.org/about/) | [✅](https://www.xnview.com/en/faq/) | [✅](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | [✅](https://github.com/immich-app/immich) | [✅](https://www.photoprism.app/features) | [✅](https://www.synology.com/en-global/dsm/feature/photos) |
| 按元数据查找 | [✅](guide/Guide.zh.md) | [✅](https://www.digikam.org/about/) | [✅](https://www.xnview.com/en/xnviewmp/) | [✅](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | [✅](https://docs.immich.app/features/searching/) | [✅](https://www.photoprism.app/features) | [✅](https://www.synology.com/en-global/dsm/feature/photos) |
| 自然语言检索 | [✅⁺](guide/Notices/Consent.md) | [✅⁺](https://docs.digikam.org/en/left_sidebar/search_view.html) | — | [✅](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | [✅](https://docs.immich.app/features/searching/) | — | — |
| 视觉匹配、排序或堆叠 | [✅⁺](guide/Notices/Consent.md) | [✅](https://docs.digikam.org/en/left_sidebar/similarity_view.html) | [✅](https://www.xnview.com/en/faq/) | — | [✅](https://docs.immich.app/features/duplicates-utility/) | [✅](https://docs.photoprism.app/developer-guide/metadata/perceptual-hashes/) | [✅](https://www.synology.com/en-us/dsm/7.4/software_spec/synology_photos) |
| 人脸识别 | [❌](guide/Guide.zh.md) | [✅](https://docs.digikam.org/en/left_sidebar/people_view.html) | — | [✅](https://helpx.adobe.com/lightroom/desktop/organize-photos/people-view.html) | [✅](https://github.com/immich-app/immich) | [✅](https://www.photoprism.app/features) | [✅](https://www.synology.com/en-global/dsm/feature/photos) |
| 修订记录或恢复原图 | [✅](desktop/Modules/Relations/Application/VersionComparison.cs) | [✅](https://docs.digikam.org/en/right_sidebar/versions_view.html) | — | [✅](https://helpx.adobe.com/lightroom/web/share-your-work/review-and-download/view-versions.html) | [✅](https://docs.immich.app/features/editing/) | — | — |
| 本地文件浏览无需导入服务器 | [✅](guide/Privacy.md) | [✅](https://www.digikam.org/about/) | [✅](https://www.xnview.com/en/xnviewmp/) | [✅⁺](https://helpx.adobe.com/lightroom/desktop/add-import-and-capture-photos/access-photos.html) | [❌](https://docs.immich.app/install/requirements/) | [❌](https://docs.photoprism.app/getting-started/) | [❌](https://www.synology.com/en-us/dsm/7.4/software_spec/synology_photos) |
| 桌面版免费商用¹ | [✅](TERMS.md) | [✅](https://www.digikam.org/about/) | [❌](https://www.xnview.com/en/faq/) | [❌](https://www.adobe.com/products/photoshop-lightroom/free-trial-download.html) | — | — | — |
| 开源实现 | [✅](LICENSE) | [✅](https://www.digikam.org/about/) | — | [❌](https://www.adobe.com/legal/terms.html) | [✅](https://github.com/immich-app/immich) | [✅](https://github.com/photoprism/photoprism) | [❌](https://www.synology.com/en-us/company/legal/terms_EULA) |

视觉匹配包含相似图查重、相似度排序或堆叠。Lightroom 的本地浏览指“本地”选项卡。另可通过 [PhotoPrism 的只读 MCP 服务](https://docs.photoprism.app/getting-started/advanced/mcp/)查询图库。

### 05　团队数字资产管理（DAM）

| 功能 | [⭐ 拾景](guide/Compatibility.md) | [ResourceSpace](https://www.resourcespace.com/) | [Daminion](https://daminion.net/) | [Bynder](https://www.bynder.com/en/products/digital-asset-management/) | [Canto](https://www.canto.com/) | [Iconik](https://www.iconik.io/) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| 元数据管理 | [✅](guide/Guide.zh.md) | [✅](https://www.resourcespace.com/) | [✅](https://daminion.net/) | [✅](https://www.bynder.com/en/products/digital-asset-management/) | [✅](https://www.canto.com/) | [✅](https://www.iconik.io/) |
| AI 检索或标注 | [✅⁺](guide/Notices/Consent.md) | [✅⁺](https://www.resourcespace.com/knowledge-base/plugins/clip-ai-smart-search) | [✅](https://daminion.net/) | [✅](https://www.bynder.com/en/products/digital-asset-management/) | [✅⁺](https://www.canto.com/product/ai-visual-search/) | [✅](https://www.iconik.io/) |
| 视觉相似匹配 | [✅⁺](guide/Notices/Consent.md) | [✅⁺](https://www.resourcespace.com/knowledge-base/plugins/clip-ai-smart-search) | [✅](https://daminion.net/) | [✅](https://support.bynder.com/hc/en-us/articles/13812016590354-Search-by-Image) | [✅⁺](https://www.canto.com/product/ai-visual-search/) | — |
| 三维模型查看 | [✅](guide/Compatibility.md) | — | [✅](https://daminion.net/docs/3d-asset-management/exploring-the-3d-viewer/) | [✅⁺](https://support.bynder.com/hc/en-us/articles/360013931519-Enable-3D-Model-Viewer-in-Asset-Bank) | — | — |
| 版本记录或元数据回退 | [✅](desktop/Modules/Relations/Application/VersionComparison.cs) | [✅⁺](https://www.resourcespace.com/knowledge-base/user/version-control) | [✅](https://daminion.net/) | [✅](https://support.bynder.com/hc/en-us/articles/360016051239-View-Assets-in-the-Asset-Bank) | [✅](https://support.canto.com/hc/en-us/articles/23002229743889-How-Versions-work) | [✅](https://www.iconik.io/) |
| MCP 客户端接入 | [✅⁺](guide/MCP.md) | [✅](https://www.resourcespace.com/knowledge-base/api/mcp) | — | [✅](https://support.bynder.com/hc/en-us/articles/39027548047890-Understanding-Bynder-MCP) | [✅](https://support.canto.com/hc/en-us/articles/53828872099217-How-to-Set-up-DAM-MCP) | [✅](https://app.iconik.io/mcp/docs/) |
| 在线审阅或批注 | [❌](guide/Privacy.md) | [✅](https://www.resourcespace.com/glossary/collaboration_tools) | [✅](https://daminion.net/docs/web-client/commenting/) | [✅](https://www.bynder.com/en/products/digital-asset-management/) | [✅](https://www.canto.com/) | [✅](https://www.iconik.io/) |
| 无需服务端即可建库 | [✅](guide/Privacy.md) | [❌](https://www.resourcespace.com/knowledge-base/systemadmin/general_requirements) | [❌](https://daminion.net/) | [❌](https://support.bynder.com/hc/en-us/articles/360015350120-Bynder-Solutions) | [❌](https://www.canto.com/cumulus/) | [❌](https://www.iconik.io/faqs) |
| 开源实现 | [✅](LICENSE) | [✅](https://www.resourcespace.com/) | — | — | — | — |

### 06　制作跟踪与审阅

| 功能 | [⭐ 拾景](guide/Compatibility.md) | [Frame.io](https://frame.io/) | [Kitsu](https://github.com/cgwire/kitsu) | [Autodesk Flow](https://www.autodesk.com/products/flow-production-tracking/overview) |
| :--- | :---: | :---: | :---: | :---: |
| 资产或素材管理 | [✅](guide/Guide.zh.md) | [✅](https://frame.io/) | [✅](https://github.com/cgwire/kitsu) | [✅](https://www.autodesk.com/products/flow-production-tracking/overview) |
| 版本或送审记录 | [✅](desktop/Modules/Relations/Application/VersionComparison.cs) | [✅](https://help.frame.io/en/articles/9101068-versioning-in-frame-io) | [✅](https://kitsu.cg-wire.com/guides/review-publishing/playlist/) | [✅](https://help.autodesk.com/cloudhelp/ENU/SG-Supervisor-Artist/files/sa-review-approval/SG_Supervisor_Artist_sa_review_approval_sa_submitting_work_html.html) |
| 团队在线审阅 | [❌](guide/Privacy.md) | [✅](https://frame.io/) | [✅](https://kitsu.cg-wire.com/guides/review-publishing/playlist/) | [✅](https://www.autodesk.com/products/flow-production-tracking/overview) |
| 制作任务分派 | [❌](guide/Guide.zh.md) | [✅](https://frame.io/) | [✅](https://kitsu.cg-wire.com/guides/production/assign-tasks/) | [✅](https://help.autodesk.com/cloudhelp/ENU/SG-Producer/files/pr-scheduling-tasks/SG_Producer_pr_scheduling_tasks_pr_tasks_pipeline_steps_html.html) |
| 音视频转录 | [❌](guide/Compatibility.md) | [✅](https://frame.io/) | — | — |
| 开源实现 | [✅](LICENSE) | [❌](https://frame.io/terms) | [✅](https://github.com/cgwire/kitsu) | [❌](https://www.autodesk.com/company/terms-of-use/en/general-terms) |

### 07　资产市场与内容库

| 功能 | [⭐ 拾景](guide/Compatibility.md) | [Fab](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | [Cargo](https://kitbash3d.com/pages/cargo) | [Chaos Cosmos](https://www.chaos.com/cosmos) | [Blendkit](https://www.blendkit.com/) |
| :--- | :---: | :---: | :---: | :---: | :---: |
| 浏览三维资产 | [✅](guide/Compatibility.md) | [✅](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | [✅](https://kitbash3d.com/pages/cargo) | [✅](https://www.chaos.com/cosmos) | [✅](https://www.blendkit.com/) |
| 从参考图找相似素材 | [✅⁺](guide/Notices/Consent.md) | — | [✅](https://kitbash3d.com/pages/cargo) | — | — |
| 预览或放置时旋转 | [✅](guide/Compatibility.md) | [✅](https://dev.epicgames.com/documentation/fab/using-the-3d-editor-in-fab) | [✅⁺](https://help.kitbash3d.com/en/articles/10628400-cargo-changelog) | — | [✅⁺](https://www.blendkit.com/blendkit-for-unreal/) |
| UE 工作流 | [✅⁺](guide/UE.md) | [✅](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | [✅](https://kitbash3d.com/pages/cargo) | — | [✅⁺](https://www.blendkit.com/blendkit-for-unreal/) |
| Blender 工作流 | [✅⁺](guide/Blender.md) | [✅⁺](https://dev.epicgames.com/documentation/fab/exporting-assets-from-fab-in-launcher) | [✅](https://kitbash3d.com/pages/cargo) | [✅⁺](https://support.chaos.com/hc/en-us/articles/36717373170833-What-V-Ray-features-are-available-in-V-Ray-for-Blender) | [✅](https://www.blendkit.com/) |
| 离线使用核心功能 | [✅](guide/Privacy.md) | [❌](https://dev.epicgames.com/documentation/fab/purchasing-and-downloading-assets-in-fab) | [❌](https://help.kitbash3d.com/en/articles/7833705-error-106-no-internet-connection) | [❌](https://support.chaos.com/hc/en-us/articles/4403298155281-Can-I-use-the-Cosmos-Library-offline) | — |
| 无需登录即可获取资产⁴ | [✅](guide/Compatibility.md) | [❌](https://dev.epicgames.com/documentation/fab/purchasing-and-downloading-assets-in-fab) | [❌](https://help.kitbash3d.com/en/articles/7204303-using-cargo-sign-in-and-sign-up) | [❌](https://documentation.chaos.com/space/VRHINO/116129907/Chaos%20Cosmos%20Browser) | [❌](https://www.blendkit.com/blendkit-for-unreal/) |
| 内置素材交易 | [❌](guide/Guide.zh.md) | [✅](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | [✅](https://help.kitbash3d.com/en/articles/7833678-how-to-access-purchased-kits) | — | [✅](https://www.blendkit.com/become-creator/) |

⁴ 拾景取回已授权的本机原件，市场工具获取平台内容。Chaos Cosmos 看 V-Ray for Rhino 的登录流程，Blendkit 看 UE 插件。Cargo 支持旋转查看 3D 高斯泼溅素材，Blendkit 支持放置时旋转。

以上按各家公开资料整理，版本和插件会影响可用范围，不作性能排名。[补充工具或提交勘误，请附官方依据](https://github.com/sheeepa/Shijing/issues/new?template=03-suggestion.md) · [回到首表](#compare)

<a name="features"></a>

## 拾景 1.0 功能全览 · 21 个环节，84 个操作要点

**一套免费开源软件，从原始文件管到工程回库。** 选一个你最熟悉的素材包，沿着下面这条流程试一遍。

| 工作环节 | ① | ② | ③ | ④ |
| :--- | :--- | :--- | :--- | :--- |
| **文件入库** | 原位链接文件夹 | 收集独立副本 | 拖入文件或目录 | ZIP 收集 |
| **来源管理** | 按批次扫描 | 扫描中查找已入库物件 | 离线查看已有档案 | 核实原介质再重连 |
| **资产身份** | 区分物件与文件 | 关联多格式表示 | 指定首选表示 | 解除错误关联 |
| **资产包** | 主包归属 | 按目录归组 | 共享公共字段 | 保留单件例外 |
| **档案整理** | 多级标签与别名 | 评分与备注 | 自定义字段 | 记录来源与许可 |
| **批量编辑** | CSV / JSON 交换 | 差异预查 | 按修订核对 | 撤回上一批整理 |
| **日常查找** | 原名与相对路径 | 展示名与标签 | 显示命中依据 | 保存智能集合 |
| **精确筛选** | 宽、深、高分开判断 | 主色与文件格式 | 组合、排除条件 | 缺少读数单列 |
| **本机智能检索⁺** | 中英文描述 | 参考图搜图 | 图片与文字联合 | 主动深度复核 |
| **跨库选材** | 按库和包授权 | 跨库只读查找 | 全局选材篮 | 按修订保存集合 |
| **方案比较** | 同时比较 2–4 件 | 确定项与备选 | 保存选择理由 | 失效引用提示 |
| **三维检查** | 材质与白模 | 线框与面法线 | UV 棋盘格 | 按材质槽查看 |
| **模型档案** | 三角面与顶点位置数 | 实测尺寸与单位 | 切换环境灯光 | 从当前视角保存封面 |
| **贴图检查** | 分离 RGBA 通道 | 平铺与接缝 | 法线与 ORM | 材质球预览 |
| **依赖与版本** | 从模型追到贴图 | 反查已知使用者 | 识别共享依赖和缺件 | 对比修订差异 |
| **质量检查** | 选材体检 | JSON 规则预设 | 单位与上下限检查 | 导出批量报告 |
| **文件交付** | 仅导出原件 | 按需附带依赖 | 检查同名冲突 | 记录操作回执 |
| **工程往返⁺** | 预查与隔离演练 | UE 选中回库 | Blender 资产回库 | 核实新增项再撤回 |
| **AI 客户端⁺** | 桌面配对 | 按操作授权 | 路径与原件权限分离 | 按连接撤权 |
| **数据保护** | 升级前核验备份 | 资料库迁移 ZIP | 新位置独立恢复 | 恢复后重新授权 |
| **任务与资源** | 暂停与继续 | 取消索引任务 | 调整预览缓存 | 释放空闲推理进程 |

**⁺** 智能搜索需另备[离线组件和兼容索引](guide/Notices/Consent.md)。[MCP](guide/MCP.md) 默认关闭。[UE](guide/UE.md) 和 [Blender](guide/Blender.md) 插件单独下载，限[已核实的宿主与输入](guide/Compatibility.md)。未知尺寸不会自动判为合格，软件记录你确认的许可，不能代替素材授权。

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
