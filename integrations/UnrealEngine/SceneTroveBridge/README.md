# SceneTrove Bridge · 拾景 UE 资产交换

**集成预览**　模块、命令、归档和回执标识已更新。下文宿主实测记录来自更名前的版本。新插件仅完成源码和桌面协议核对，尚未在宿主内复验。请使用配套版本和独立测试工程。

**Integration preview**  Module, command, archive and receipt identifiers changed. Host observations below refer to earlier builds. This revision has source and desktop protocol checks only. Use the matching plug-in in a separate test project.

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
