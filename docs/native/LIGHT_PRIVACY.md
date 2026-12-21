# 拾景 Shijing · 轻量版

## 隐私与资料

- 首次确认或选装时，可能向 GitHub、PyPI 文件站、所选模型站点及其文件分发服务请求公开文件。自动模式可能联系两个模型站点。程序不发送素材、文件夹、账户标识、提示词或图片。

- 同意后安装或复用智能检索，链接后自动建库。图片说明与独显加速分别选装。下载前展示来源和大小，可只选本机文件。文件服务商会收到 IP 地址、请求的文件名和传输范围等必要信息。仅当本机有有效选择时才启用智能服务。按名称查找不需要启用这些组件。
- 联网选择仅针对本次下载。手动暂停、退出或失败后不会在下次启动时静默联网。已校验的分块与归档缓存在当前账户的 Shijing/ComponentCache 目录，可供同一账户复用。不同资料库的启用决定分别保存。
- 当前账户的本地应用数据中保存资料库对应的同意状态、授权说明版本、搜索模式和自动建库设置。授权说明或所需组件身份改变时重新确认。不会把你的检索词写入这些偏好。

- 本版按你确认的目录链接素材。读取文件名、相对目录、类型、预览、资产元数据与依赖信息，不移动来源原件。选择工程描述文件后才读取本次预查涉及的目标证据。请仅选择有权处理的本机内容。
- 资料库中可能保存来源的本机路径、缩略图、扫描记录、手工更正、收藏、篮子、场景方案及备注。使用 AI 时还会生成索引、向量和可选的图片说明。它们可能包含敏感信息，请像保护原始素材一样保护资料库和备份。
- 文字、参考图和修改要求在本机处理。外部图片由你选择，程序将图像内容交给本机核心。查找相似物件或改款不需要将参考图作为新来源加入资料库。识图输出由模型生成，可能有误。
- 界面、核心与部分推理组件在本机通信，可能使用 127.0.0.1 临时端口。无需配置公网端口。本版没有云端推理、应用内自动更新或自动上传诊断的功能。此说明只描述拾景本身，不代表 Windows、安全软件或用户自选同步目录的行为。

## 文件存放与控制

- 许可依据、作者、核实人、版本关联、检查规则、制作规范与回执保存在本机。请勿在来源网址或备注中填写凭据。只读检查只接收所需测量值。制作台副本可能包含原始素材和元数据，材质建议清单包含所选文件名。请自行核对后再分享。
- 资料库中的 WorkshopCopies 存放制作副本和保留批次。UsageReports、MaterialReports 保存主动导出的用途清单和材质建议。数据库备份不代替原件与制作副本备份。

- 「管理来源与备份」显示当前 LibraryData 位置。安装版空库默认在当前账户的本地应用数据下，便携版默认在 Try 下。首次自选位置、安装时复制资料或恢复备份会改变实际存放处。
- 即使使用便携版，显示语言与资料位置记录也可能保存在当前 Windows 账户的本地应用数据中。安装器使用临时解包目录和本机安装凭据。模型组件、索引、备份和导出的 PreflightReports 清单占用独立空间。
- 断开来源或停用组件会改变可用范围，不等于擦除历史记录或备份。卸载保留用户资料、额外文件和已移出的程序。要长期停用，请先关闭所有窗口并核对自己的备份。请勿删除不确定归属的目录。
- 导出的依赖清单只包含本次编号、版本、计数及检查结果。即便脱敏，依赖关系和规模仍可能涉及保密项目。反馈问题时可提供版本、操作步骤和经检查的错误文案。请勿发送资料库、模型、路径、凭据、原件、截图原件或未处理的日志。

## Privacy and data

- Approved downloads can contact GitHub, PyPI file hosting, the selected model hosts and their delivery services. Automatic may contact both model hosts. No asset, folder, account identifier, prompt or image is sent.

- After consent the app installs or reuses Smart Search and builds a local index for linked folders. Captions and GPU acceleration are optional. Review the source and size before a download, or choose local files. File hosts receive the IP address, requested files and byte ranges. Name search works without enabling the components.
- Network approval is per download. Paused, interrupted or failed transfers need another confirmation. Verified blocks and archives may be reused from Shijing/ComponentCache under this Windows account. Each library has its own activation decision.
- Local app data for the current account stores a per-library decision, a terms fingerprint and search and indexing preferences. A change to the terms or required component identities requires another confirmation. These preferences contain no search text.

- Shijing reads the folders you approve. It reads names, relative paths, types, previews, metadata and dependencies without moving source originals. Choosing a project descriptor allows a static check of the relevant target files. Select only local content you may process.
- The library can contain local paths, thumbnails, scan records, manual corrections, favorites, basket contents, scene plans and notes. Optional AI creates indexes, vectors and captions. Treat the library and its backups as sensitive as the originals.
- Text, reference images and changes are processed locally. The app sends the contents of a selected external image to the local core. You can look for similar items or variations without registering the reference as a new source. Generated captions can be inaccurate.
- The desktop app, core and some inference processes communicate locally and can use temporary ports on 127.0.0.1. No public port is required. This version has no cloud inference, automatic in-app updates or automatic diagnostic uploads. Windows, security software and user-selected sync folders have their own behavior.

## Storage and control

- Credits, permission evidence, reviewer names, links, rules, policies and receipts stay local. Do not enter credentials. Read-only checks receive requested measurements. Workshop copies may contain original media and metadata. Material reports contain selected names. Review before sharing.
- WorkshopCopies stores outputs and retained batches. UsageReports and MaterialReports hold user-requested exports. Back up originals and output files separately from the database.

- “Sources & backups” shows the current LibraryData location. A new installed library defaults to local app data for this Windows account. Portable copies default to Try. Custom storage, copying a previous library and restoring a backup can change the actual location.
- Even in portable mode, language and library location preferences can be saved in local app data. Setup uses temporary extraction and a local installation receipt. Optional components, indexes, backups and exported PreflightReports occupy additional disk space.
- Disconnecting a source or disabling a component changes access. Previous records and backups may remain. Uninstall retains user data, additional files and retired binaries. Close all windows and verify backups before long-term retirement. Leave folders of uncertain ownership in place.
- Dependency reports contain ordinals, versions, counts and check results. Even redacted project structure or counts may be confidential. When reporting issues, share only a version, reproduction steps and reviewed error text. Keep private files, credentials, paths, models, original screenshots and raw logs on your machine.
