# SceneTrove Bridge · 拾景 UE 资产交换

## 在拾景搜工程，在 UE 选中资产

1. 在单独的测试工程中启用本版 SceneTroveBridge。GitHub 提供 UE 5.9.0 Win64 插件源码，需自行编译。先备份，不要覆盖已有插件。
2. 在拾景中新建测试资料库，链接工程目录或 Content 目录并完成扫描。名称搜索无需模型。语义检索需要兼容的本地模型和索引，深搜由用户主动触发。
3. 在 UE 控制台运行 `SceneTrove.Connect`，选择工程外的独立交换目录并确认。在拾景底部 UE 菜单选择「连接 UE 交换目录…」，选同一目录。连接不会自动授权新来源。
4. 从 UE 菜单选择工程。多个工程同名时核对会话短码。搜索范围只包含已链接、已扫描的可用资产，没有命中时范围保持不变。选「全部已链接来源」可退出工程范围。
5. 选择同一工程的 1–24 个已保存资产，点击「→ UE」或按 Alt+B。在内容浏览器核对选中结果。此操作不重新导入，也不保存工程。支持工程 Content 及已挂载的工程插件 Content 中的 .uasset 和 .umap。仅有磁盘文件但尚未在 UE 注册的对象、重定向器及身份不明确的包不能定位。
6. 在 UE 内容浏览器中右键单个资产，选择「在拾景中定位」或「在拾景查看所属资产包」。文件被改名、移动或替换后请刷新扫描。断开用 `SceneTrove.Disconnect`，拾景端可停止工程定位。

**验证范围**　UE 5.9 隔离测试工程已验证插件加载、资产注册和选中回读。自动化联调用测试插件和进程间报文中继。普通桌面原版直连、菜单点击、窗口焦点及两个同时可见的编辑器仍需交互验证。

## Search in SceneTrove and select in Unreal Editor

1. Build the UE 5.9.0 Win64 SceneTroveBridge source and enable it in a separate test project. Back up first. Keep existing plug-ins intact.
2. Create a test library, link the project or its Content directory, then scan it. Name search works without models. Semantic search needs a compatible local index. Start deep search explicitly.
3. Run `SceneTrove.Connect` in the editor console and approve a private exchange folder outside the project. Choose that same folder under UE → Connect UE exchange folder in SceneTrove. Connecting grants no new source access.
4. Choose a project in the UE menu. Use the short session identifier for duplicate names. Only scanned, available assets from linked sources are eligible. Empty results stay in scope. Choose All linked sources to reset.
5. Select 1–24 saved assets from one project and click → UE or press Alt+B. Check the selection in the Content Browser. Navigation imports nothing and does not save the project. Supported files include .uasset and .umap in project Content or mounted project plug-in Content. Unregistered files, redirectors and ambiguous packages cannot be selected.
6. Right-click one asset in the Content Browser and choose Show in SceneTrove or Show pack in SceneTrove. Rescan after renaming, moving or replacing files. End the session with `SceneTrove.Disconnect` or stop navigation in SceneTrove.

**Test coverage**  Isolated UE 5.9 projects verified plug-in loading, asset registration and selection readback. Automated integration used a test module and a message relay. Direct interaction between unmodified apps, menu clicks, window focus and two visible editors still need interactive verification.

Windows x64 · Unreal Engine 5.9.0 · BuildId 61469031 · Editor · Beta

把拾景中的静态资产送到明确选定的工程，再从内容浏览器将自己有权复制的资产收回资料库。插件按项目启用，默认关闭。桌面应用无需安装本插件。

## 第一次使用

1. 在自行取得许可的 UE 5.9.0 中新建一个空白 C++ 测试工程并关闭编辑器。保留项目备份。先用自己制作的简单静态模型和贴图试用。
2. 将整个 `SceneTroveBridge` 目录放入工程的 `Plugins`。确认目录结构为 `Plugins/SceneTroveBridge/SceneTroveBridge.uplugin`，同级有 `Source`。不要覆盖已有插件或安装到引擎目录。
3. 重新生成工程文件，使用对应版本的 C++ 工具链编译项目的 Win64 Development Editor 目标。在这个工程的插件面板中启用并按提示重开。
4. 在拾景选中单材质槽静态 FBX 及一张基础色 PNG，核对使用权，创建交付归档。在编辑器控制台执行 `SceneTrove.Receive`，选择 `SceneTroveArchive.json`。检查目标工程、拟新增和复用的内容后再确认。接收后在内容浏览器定位，不会向关卡放置实例。
5. 保存并重开工程，执行 `SceneTrove.Verify` 核实本次操作。回库时可在内容浏览器选择静态网格，右键选择「添加到拾景」，核实返回目录后再收集。请保留 `Saved/SceneTrove` 回执，遇到冲突先核对，避免重复写入。

[完整构建、连接、迁移、回库及恢复说明](BUILD.md)

支持范围限已验证的静态资产流程。复杂蓝图、骨骼动画、地图、任意引擎版本和通用工程撤销不在此范围内。只处理可合法使用、复制和传输的内容。请勿将其他人的商业素材或工程放入公开仓库。

## English

This optional project plug-in transfers static assets between SceneTrove and the Unreal Editor Content Browser. It is disabled by default. It can receive an archive, check dependencies, reuse matching assets, verify a saved operation after reopening the project and return selected static meshes with supported dependencies.

Use a new, backed-up C++ test project and your own licensed Windows x64 build of UE 5.9.0. Close the editor. Copy this folder into the project's Plugins directory. Keep the descriptor next to Source. Regenerate project files and build the Win64 Development Editor target. Enable the plug-in only for that project.

Start with a single-slot static FBX and a base-color PNG that you own. Create an archive in SceneTrove. Run `SceneTrove.Receive`, choose the archive manifest and review the project, additions and reuse before confirming. Save, reopen and run `SceneTrove.Verify`. For the return path use **Add to SceneTrove** on selected static meshes. Keep the operation receipts. See the [build and transfer guide](BUILD.md) for limits and recovery.

## 许可 / License

拾景自研插件代码适用 [Apache License 2.0](LICENSE)，请保留 [NOTICE](NOTICE)。引擎、SDK、预编译编辑器模块和用户资产均未附带。Epic 的技术和商标不在本项目授权范围内。引擎使用及相关内容的分发须遵守各自适用的许可。

The original SceneTrove plug-in code is available under Apache-2.0. No engine, SDK, compiled editor module or user asset is included. The code license does not grant rights to Epic technology, trademarks or third-party assets. Obtain Unreal Engine separately and review the [Unreal Engine EULA](https://www.unrealengine.com/eula/unrealengine). SceneTroveBridge is independently maintained and has no affiliation with or endorsement by Epic Games.
