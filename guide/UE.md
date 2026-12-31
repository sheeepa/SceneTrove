# 拾景 SceneTrove · UE 5.9 项目插件

**集成预览**　模块、命令、归档和回执标识已更新。既有宿主实测记录来自更名前的版本。新插件仅完成源码和桌面协议核对，尚未在宿主内复验。请使用配套版本和独立测试工程。

**Integration preview**  Module, command, archive and receipt identifiers changed. Host results refer to earlier builds. This revision has source and desktop protocol checks only. Use the matching plug-in in a separate test project.

## 使用范围

适用范围限 Windows x64、UE 5.9.0、BuildId 61469031 的独立测试工程。两个桌面包都不含引擎或已编译编辑器模块。从完整源码的 integrations/UnrealEngine/SceneTroveBridge/ 目录或独立附件 SceneTroveBridge-UE5.9-Source.zip 取得插件源码，先核对校验表。使用者须自行取得对应引擎及构建工具的使用权。切勿覆盖现有插件或在制作工程上试验。

### 从源码构建

新建一个空白 C++ 测试工程并关闭它。在工程根目录创建 Plugins，把自研源码的 SceneTroveBridge 文件夹放在其中。确认插件描述文件位于 `Plugins/SceneTroveBridge/SceneTroveBridge.uplugin`，Source 与它同级。重新生成工程文件，在已获许可的 UE 工具链中构建该工程的 Development Editor、Win64 目标。检查构建结果与当前编辑器版本一致。若提示其他版本的二进制，停止并从对应版本源码重新构建，不从其他工程复制模块。用项目插件面板在这个工程中单独启用。停用前断开会话并保留 Saved/SceneTrove 下的回执。

## 导入一件静态资产

1. 只在获准的新建、空白测试工程使用。关闭该工程的编辑器，按上述步骤部署到此工程的 Plugins 下。若已有同名目录请停止。不要向引擎目录、用户默认配置或其他工程写入文件。只在此测试工程启用插件。
2. 在拾景中选择一个独立静态 FBX 和一张基础色 PNG。两件均须已核准使用与复制。此路径仅处理一个材质槽，不导入骨架或动画。使用简短的字母、数字或下划线文件名，确认没有引用其他资源。在「工程交付与使用记录」中核对目标并创建新归档。
3. 在专用编辑器的控制台输入 `SceneTrove.Receive`，从刚创建的目录中选择 SceneTroveArchive.json。核对工程名、输入文件、目标包名和操作号。只有在内容可信且目标正确时确认。首次导入会创建并保存网格、材质与贴图，随后在内容浏览器中定位。此操作不在关卡中放置实例。
4. 已有输出需重新核实。原件、目标或依赖变化时停止并检查差异。保留 Saved/SceneTrove 下的意图和回执。存在未完成的意图时，先核实各包是否已保存，不要删除意图后强行重试。旧回执不代表工程仍在使用该资源。
5. 关闭并重新打开同一测试工程。在控制台执行 `SceneTrove.Verify`，选择 Saved/SceneTrove 中该操作号下的 saved.json。核对网格、材质槽与基础色贴图。回到拾景选中原来的两项修订，用「核实重开回执」选择同一目录的 reopened.json。核对目标后再登记。编辑器只在另一次会话完成核对后生成报告。
6. 在内容浏览器选中该网格，执行 `SceneTrove.Return`，核对相应 saved.json，确认收集网格、材质和贴图。验证 Returned/result.json 之后，在拾景中收集同级 Content 文件夹。保留原生目录和挂载关系。托管复制可在收集后脱离导出目录，显式链接需要保留该来源。
7. 需要撤回时，先备份并检查后续引用，保留复用或已修改的对象。无证据时不要删除文件。仅在隔离试验中核对过封闭目标的可逆撤回，不提供任意工程的一键还原。

## 定向发送与原生迁移

1. 在已保存的独立工程执行 `SceneTrove.Connect`，选择私有的本机交换目录。请放在工程、资料库和原件目录之外。回到拾景，选中要交付的修订，打开「工程交付与使用记录 → 发送到已连接的工程」，选择同一交换目录。逐项核对宿主、工程名和八位连接码。
2. FBX 与 PNG 使用上面的单槽流程。要迁移原生包，请选静态网格入口，保留原来的 Content 相对路径。默认带上已核实的必需依赖。只有你明确勾选「包含选中项目的整个来源分组」时，才会展开分组内的所有入口。请记下清单中列出的全部网格，核对每个挂载点、类和所需模块。
3. 确认发送后，请在五分钟内把清单拖到对应工程的内容浏览器 **Content 根目录**，或通过 `SceneTrove.Receive` 选择 SceneTroveArchive.json。在 UE 单独核对新增、复用和工程位置，确认后才会迁入。不要拖到场景、集合或子目录。停止接收可用 `SceneTrove.Disconnect`。
4. 重开工程并按原号执行 `SceneTrove.Verify`。核实整组时，在拾景选中本次展开后的**全部网格入口**，选取同一操作的 reopened.json。登记的新增和复用数包含依赖。它们记录的是上次核实结果。

本版原生迁移只接受匹配上述引擎构建、保留 `/Game` 挂载的独立 .uasset 文件。支持静态网格、普通材质和 Texture2D。单件最大 64 MiB，每批最多 64 件且不超过 128 MiB。地图、脚本、软引用、外部挂载、缺失模块和附带散装数据的包不在此路径内。不会自动启用其他模块。只交付可信来源。遇到同名冲突、已改动文件或未完成意图，请先核实原操作。

## 从内容浏览器批量回库

保存所有改动，选择一个或多个静态网格，右键选择「添加到拾景」。核对所选网格、依赖、体积、复制权和新目录。确认后，插件把原生副本写入 `Saved/SceneTrove/<操作号>/Returned/Content`，相邻的 result.json 记录成员摘要。回到拾景，选择该 Content 目录，预查后确认收集到新的托管目录。为目录改名会保留 Content 一层。仅链接时须保留副本来源。任何一步失败，请保留原目录、临时目录与回执，按原号核实。

## 证据与限制

成品模块与测试模块分别记录。成品模块核验加载与正常退出。使用同一插件源码的测试模块核实两份手动归档和一次定向交付，调用原生导入与保存，断开输入后重开核实。另验原生包按需和整组迁移、内容浏览器实际多选、菜单注册、改动保护及主动回库。文件选择、弹窗确认、鼠标拖放、多槽、多工程同时写入、其他 UE 版本、全局安装和真实用户工程未纳入。回退时关闭测试工程，保留工程和资料库副本，在独立位置恢复导入前的工程备份。

## English

The historical test used UE 5.9.0, BuildId 61469031, Windows x64. Use integrations/UnrealEngine/SceneTroveBridge/ in the full source tree or download SceneTroveBridge-UE5.9-Source.zip separately. Verify the release checksums. Neither desktop package ships the engine or a compiled editor module. Use a licensed toolchain in a new isolated test project. Never overwrite a plug-in or modify an engine installation, default profile or existing production project.

### Build from source

Close the new, empty C++ project. Place the source at `Plugins/SceneTroveBridge/SceneTroveBridge.uplugin` under the project, with Source beside the descriptor. Regenerate project files. Build the project's Win64 Development Editor target with the matching engine toolchain. If the editor reports a different BuildId, stop and rebuild from compatible source. Enable only for that test project. Disconnect before disabling the plug-in and preserve the receipts under Saved/SceneTrove.

1. Close the dedicated editor. Build the module under the project’s Plugins folder as described above. Stop on any name conflict. Enable it only in this project.
2. In SceneTrove choose one self-contained static FBX with one material slot and one base-color PNG. Review usage and copying rights. Use distinct short filenames with letters, digits and underscores. Choose Project delivery and history and create an archive. No skeletal meshes, animations or external dependencies are supported in this route.
3. In the isolated editor console enter `SceneTrove.Receive`. Select SceneTroveArchive.json. Verify the destination project, package names, inputs and operation before confirming. The plug-in creates and saves a mesh, material and texture, then requests Content Browser selection. No level instance is placed.
4. Keep the intent and receipt under Saved/SceneTrove. Verify pending results against actual packages before retrying. Do not discard the intent to force a retry. A previous receipt alone cannot confirm current usage.
5. Restart the dedicated project and run `SceneTrove.Verify`. Choose saved.json under the matching operation in Saved/SceneTrove. Check the material slot, texture and selected asset. In SceneTrove select the two original revisions and use Verify a reopen receipt to review the adjacent reopened.json before recording usage.
6. In the Content Browser select the mesh, enter `SceneTrove.Return` and review the matching saved.json. After confirming the three native packages, verify Returned/result.json and collect its adjacent Content folder into a separate managed location. Preserve the mount structure. If you choose a link, keep its source available.
7. Back up before withdrawing anything. Preserve changed, referenced and reused assets. To roll back, restore the pre-import project backup into a separate location.

## Connected delivery and native packages

1. Save the isolated project. Run `SceneTrove.Connect` and choose a private local exchange folder outside the project, library and sources. In SceneTrove select the revisions and choose Project delivery and history → Send to a connected project. Select that folder and compare the host, project name and eight-character code.
2. For a native transfer select static mesh entries. The default includes their verified dependencies. Select the complete source group option only if you intend to expand every selected group. Note all mesh entries and review the listed mounts, classes and module requirements. For FBX and PNG use the single-slot limits above.
3. After approving the send, drop the manifest onto the **Content root** in the receiving Content Browser or choose SceneTroveArchive.json with `SceneTrove.Receive`. Review the destination and the proposed additions and reuses in UE within five minutes. Confirm in the editor. Avoid subfolders, collections and scene views. Use `SceneTrove.Disconnect` to stop receiving.
4. Reopen the project and run `SceneTrove.Verify` for that operation. In SceneTrove select **all expanded mesh entries** for a whole-group receipt. Review the matching reopened.json. Counts include dependencies. Registered usage refers to that verification time.

Use trusted standalone .uasset files saved by the indicated engine build under their original `/Game` mounts. This route covers static meshes, materials and Texture2D, up to 64 MiB per file, 64 files and 128 MiB per operation. Maps, scripts, soft references, external mounts, missing modules and separate bulk files fall outside the supported route. No module is enabled automatically. Resolve conflicts, edits or pending operations before proceeding.

## Batch return from the Content Browser

Save your changes and select one or more static meshes. Right-click and choose **Add to SceneTrove**. Confirm the selection, dependencies, size, copy rights and new destination. The adapter places native copies under `Saved/SceneTrove/<operation>/Returned/Content` and records their digests in the adjacent result.json. In SceneTrove choose that Content folder and review collection into a new managed directory. A renamed copy retains the Content layer. If you choose a link, keep the source available. Keep partial folders and receipts for reconciliation after an interruption.

The production binary and test binary have distinct evidence. Startup and exit are checked on the production module. The isolated test build uses the same implementation to read two manually selected archives and one connected transfer, import, save, restart with the inputs detached, select the object and export the packages. A separate check exercised native dependencies, group transfer, actual multi-selection, menu registration, refusal after edits and batch return. Interactive prompts, manual drag and drop, general-purpose rollback, multi-slot models, other versions and existing projects remain outside the verified scope.
