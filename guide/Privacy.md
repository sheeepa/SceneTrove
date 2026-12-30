# 拾景 · 本机资料与隐私

## 拾景读取什么

你决定链接哪些目录、导入哪些文件。拾景读取所选来源中的文件、预览、格式信息与必要的关联文件。启用变更检测后，程序会核对相应目录的变化。解除链接不删除原始资产。跨库查找按本次选择读取另一份已关闭资料库的获准范围。

## 本机保存什么

- 应用用户数据下的 Shijing / Studio / Basket.sqlite 保存选材引用、顺序、操作范围摘要、回执和已批准的客户端标识与显示名。它不保存图片、原件路径或连接密钥。关闭库和撤销授权后，旧引用与操作历史仍在本机，需重新核权。单库备份不包含应用全局选材篮。
- 资料库中的 Catalog 保存目录、缩略图、文件修订、人工更正、标签、备注、选材、来源记录、任务与操作历史。它们可能包含文件名、本机路径或商业信息。
- 每库每天首次变更触发一次本地备份，默认保留七份。在「备份资料库」里可以调整或关闭自动备份。备份包含来源记录和手选封面。即使已解除链接，历史副本也可能保留这些信息。
- Backups 中的数据库备份与手动生成的归档、RepairCopies 中的修复副本各有自己的范围。数据库备份不包含外部原件、模型或全部工作副本。另行备份这些资料。迁移时保留旧库，按需重新批准来源。
- Components 和 ModelsV1 保存本机组件、配置、批准记录及派生索引。智能检索可能在本机处理文件名、展示名、已确认的标签、别名、分类、可核实尺寸、预览及参考图。索引可保留名称、确认元数据及向量。请像保护资料库一样保护它。复用时，原有组件可留在原目录。图片描述和整理建议可能包含素材信息。
- 文件收集、导出和制作会在本机留下路径、摘要、批次记录和副本。拖出及复制操作会向接收方提供本机文件引用，系统剪贴板可能保留这些信息。请自行核对许可及接收程序的行为。
- 新库的位置和语言偏好保存在 UserData/Settings。安装版使用当前用户的本地应用数据目录，便携版使用 App 旁的独立目录。分享目录、导出资料或备份前请核对其中的内容。

资料库迁移 ZIP 包含整个库的管理记录和路径，以及另外确认复制的原件和依赖。迁移包不加密，请只在可信位置保存。迁移必须单独授权。该迁移动作不允许外部客户端提供目标位置，也不会向它返回 ZIP 或原件。单独批准的路径与原件权限见下文。恢复不会重新启用来源访问、客户端、模型授权或待执行操作。

词表 JSON 可能包含你自定义的分类、标签、别名和颜色。使用数、单件别名和旧路径保留在本库。改名记录和上一次撤销所需的内容会随库备份。

CSV 和 JSON 整理资料以明文保存在你指定的本机位置。内容可包括原名、库与资产编号、修订、标签、别名、自定义属性和私人备注。分享前请在本机核对并移除敏感内容。委托交换的回执不返回文件、路径或表格内容。

离线工程演练在应用设置的 Delivery.sqlite 保存模拟目标名称、虚拟映射、所选修订标识、操作号、内容摘要和模拟结果。该记录不包含原件和可复用的执行批准。退出后不会自动连接真实宿主。检查报告 JSON 可含名称、修订标识和测量值。离线计划可见虚拟映射，分享前请核对。

## AI 访问

场景读取进程接收本次主文件和已核验的必要依赖，不接收资料库或工程位置。交互视口在本机运行，保存封面由你主动触发。

本版本的模型推理在本机进行。程序不自动下载模型、调用云端推理、上传诊断或自动更新。MCP 默认关闭，连接默认只读。开启后，每个连接都需要你核对配对码并批准特定资产包。缩略图、标签和展示名整理与撤销、确认物件关联、选材篮、集合保存、导出预查与一次本库备份需分别授权。备份不向客户端提供副本。已提交的整理回执在库内保留请求号、客户端身份、可选的显示名称和输入摘要。名称相同不会共享历史。导出预查不传出路径或文件。应用在本机保存目标标识摘要、交付状态与回执关联，核对未决操作前请勿清理。你可撤销连接或关闭当前会话。

获准客户端可以收到查询结果、物件名称和已知属性。外部客户端可能保存这些信息，或把问题、结果及图片发送到云端。撤销只能阻止后续访问，无法收回已经返回的数据。请在批准前核实客户约定、资产许可和客户端的数据处理方式。

# Shijing · Local data and privacy

## What Shijing reads

You choose the linked directories and files. Shijing reads selected assets, previews, format information and required companion files. Change detection checks the configured roots. Unlinking a source leaves originals in place. Cross-library searches read only the approved scope of the selected closed library.

## What stays on this computer

- Shijing / Studio / Basket.sqlite in application data stores ordered references, scope digests, receipts and approved client IDs and labels. It contains no images, source paths or session keys. References and operation history remain local after closure or revocation and need fresh access checks. Library backups exclude the shared basket.
- Catalog stores the inventory, thumbnails, revisions, corrections, tags, notes, selections, provenance, tasks and operation history. These may include filenames, local paths or confidential information.
- The first change of the day creates a local backup for that library. Seven are kept by default. Adjust or disable automatic backups in Back up library. Backups include source records and custom covers. Existing copies can retain them after a source is unlinked.
- Database backups in Backups, user-created archives and repair copies in RepairCopies have separate scopes. Back up external originals, models and working copies separately. Keep the old library during migration and review source permissions.
- Components and ModelsV1 store local components, configuration, approvals and derived indexes. Local processing can include names, confirmed titles, tags, aliases, categories, verified dimensions, previews and reference images. The index may retain names, accepted metadata and vectors. Protect it like the catalog. Reused components may stay in their existing locations. Captions and suggestions may describe asset contents.
- Collections, exports and processing can leave local paths, hashes, batch records and copies. Dragging or copying files exposes local file references to the recipient. The system clipboard may retain them. Check permissions and the recipient's handling of that data.
- Preferences live in UserData/Settings under the current account’s local application data for installed builds, or beside App in the portable edition. Review the contents of exports, backups and folders before sharing them.

A migration ZIP includes the entire catalog and local paths, plus the originals and dependencies confirmed for copying. The file is unencrypted. Keep it in trusted storage. Migration requires separate approval. The external client cannot choose a destination or retrieve the archive or originals through this action. Restore keeps source access, clients, model permissions and pending actions disabled.

Vocabulary JSON may include personal category names, tags, library aliases and label colors. Usage counts, individual aliases and former paths stay local. Backups preserve vocabulary history and the latest undo state.

CSV and JSON metadata exports are plain text at a local destination you choose. They can include original names, library and asset IDs, revisions, tags, aliases, custom fields and private notes. Review and remove sensitive content before sharing. A delegated exchange receipt omits files, paths and table contents.

Offline trials use Delivery.sqlite in app settings for simulated target labels, virtual mappings, revision IDs, operation IDs, content digests and simulated results. No originals or reusable approval are stored there. Exiting does not connect to any host. Report JSON may include names, revision IDs and measurements. Review virtual paths before sharing an offline plan.

## AI access

The scene reader receives the selected file and approved companion bytes, without a library or project location. Interactive viewing stays local. You choose when to save a cover.

Model inference runs locally. The application does not automatically download models, use a cloud inference service, upload diagnostics or perform automatic updates. MCP is off by default and starts with read access only. Each connection needs a matching pairing code and your approval for selected packs. Thumbnails, tag and title edits with undo, relationship changes, basket access, collection writes, export preflight and one local backup require separate approval. The client receives no backup files. The library retains request IDs, client identities, optional labels and input digests for committed changes. Labels alone grant no access. Preflight discloses neither paths nor files. Local delivery records include target identity digests, status and receipt references. Keep these until pending transfers have been reconciled. Revoke access or close the session to end a connection.

Approved clients can receive search results, asset names and known attributes. A client may retain this information or send prompts, results and images to a cloud service. Revocation cannot retrieve data already disclosed. Review client agreements, asset licenses and the external client’s data practices before granting access.

## 宿主交换 / Host exchange

配对时授权的参考图仅供本次连接检索，客户端不能获得参考图字节。工程历史查询不返回本机工程路径。归档包含所选原件、相对文件名、资料库与修订标识、许可摘要和校验表。独立 Blender 资产文件及其相邻的 .blend.shijing 文件夹可保存对象名、操作号、来源标识、原件副本、历史状态和文件摘要。登记重开回执时仅读取用户所选报告和对应本机工程，核对后在库中记录历史使用。请勿随意分享归档、工程或回执。移除程序不会删除这些文件。

A reference approved in the desktop stays in the current connection and is not sent to the client. Historical usage responses omit local project paths. Archives include selected originals, relative names, library and revision identifiers, rights digests and checksums. The dedicated Blender file and adjacent .blend.shijing folder can contain source copies, object names, identifiers, receipts and hashes. Recording a reopen receipt reads the selected report and corresponding local file, then records a historical use in the library. Review them before sharing. Removing the application leaves these files in place.

## UE 工程本机记录 / Local UE project records

在获准的新工程启用插件并确认导入时，Saved/Shijing 会保存本机目标路径、操作号、会话标识、资产与许可摘要、版本和原生包摘要。插件在重开核实后保存报告。主动回库会保留所选网格与材质、贴图的副本。回执包含工程路径，请与工程一同保护。拾景核对后保存工程身份摘要与历史使用信息。重新配对不会恢复原工程的写入授权。

The project-local adapter records the target path, operation and session identifiers, input revisions, permission and file digests under Saved/Shijing. A new session checks the objects before creating the reopen report. An explicitly requested return preserves copies of the mesh, material and texture. Protect these files with the project. The library records a project identity digest and historical usage. Reconnecting cannot restore a prior approval.

## 单独批准的路径与原件 / Separate file permissions

五项基础读取、缩略图以及普通交付授权不包含原件路径与文件内容。单独核准一件原件后，仅指定连接可在有效期内获取路径或原件内容。分享路径可能暴露用户名、项目名和目录结构。接收方可以依自己的系统权限访问该位置。原件可能包含作者、位置、设备和其他元数据。外部客户端可能把收到的内容转发给云服务。请核对复制许可和接收方。停止或撤销访问可拒绝后续请求，不能收回对方已收到的路径和文件。

Only a separate, time-limited grant for one selected revision can disclose a local path or file content to a paired client. A path may identify a user or project. The recipient may have its own system access to that location. A file can contain sensitive metadata. Review copying rights and trust the recipient before sharing. An external client may forward data to a cloud service. Revoking access blocks further requests but cannot retrieve path information or file data already delivered.

## 本机连接目录 / Local exchange folder

连接后，所选目录按会话保存工程文件名、宿主及版本、接收能力、会话编号、工程身份摘要和用于判断接收方是否仍在运行的锁文件。发送会留下归档、所选原件副本及授权摘要。请把目录保存在可信的本机位置。关闭连接会释放锁，但不会删除归档。连接码用于你核对接收方，不能替代系统访问控制。核对并备份后，按自己的资料保留规则处理不再需要的副本。

Each session records a project filename, host version and capabilities, a session ID, a project identity digest and a live lock in the selected local folder. A send leaves a copy of the approved files and permission digests. Use a private location. Disconnecting releases the lock and keeps the archive. A displayed code helps you compare endpoints. Access still depends on local filesystem permissions.

## 工程副本与运行状态 / Project copies and process state

原生交接清单可以包含虚拟包名、类、依赖、所需模块、所选范围和内容摘要。工程内 Saved/Shijing 保存目标路径、意图、包归属、重开历史和主动回库的文件副本。只在可信的本机位置保留这些文件。关闭连接或撤权不会收回先前确认的副本。

选择与当前 UE 同时进行 CPU 查找时，会在内存中比对进程编号和启动时间，核实可用内存及编译状态。不会读取工程内容或记录编辑器命令行。可在离线模型面板撤销，关闭资料库后也会失效。

A native transfer can carry virtual package names, classes, dependencies, required modules, selection scope and content digests. Saved/Shijing in the project holds target paths, intents, package ownership, restart records and copies explicitly returned for collection. Store them locally in a trusted location. Disconnecting or revoking access cannot recall copies already made.

An opt-in CPU lookup alongside UE checks process identity and start time in memory, available memory and compilation activity. This check does not read project content or store the editor command line. Revoke access in Offline models or close the library.

## 后台运行 / Background mode

收起到托盘仍保持资料库打开，现有 MCP 授权按原范围和有效期继续。离开共用电脑前，请撤销不再需要的授权，或选择退出并等候收尾。程序不会因为收起到托盘而设置开机启动或安装服务。

Background mode keeps the library open. Existing MCP grants retain their scope and expiry. Revoke unnecessary permissions before leaving a shared PC, or quit and let pending work settle. Hiding in the tray does not enable automatic startup or install a service.
