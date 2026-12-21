# 拾景 Shijing · beta.15 · Windows x64

## 快速开始

1. 测试版请核对来源与校验值。运行 Shijing-Setup.exe，确认安装位置后点「打开拾景」。便携版请将 Shijing-win-x64.zip 完整解压到可写文件夹，打开 Try 文件夹里的 Shijing.Wpf.exe。无需编译、安装 Python 或配置 .NET 10。
2. 选择空白资料库的位置，或选择已核实的同版资料。请把资料库和资产分开放。不要使用原始项目文件夹作为资料库。
3. 可以先按名称搜索。要用中文、英文、混输或参考图查找，阅读说明后确认启用智能搜索。检查包名和来源。联网确认后，从 GitHub Releases 和 PyPI 获取运行文件，模型权重可选魔搭或 Hugging Face。自动模式先尝试魔搭。也可选本机的 Shijing-Search-2.sjpack，或复用旧库。每次联网都要确认。
4. 在管理来源中选择资产目录，核对后确认「仅链接」。可以边浏览边等建库。按 F1 查看帮助，顶部语言按钮可切换中文和英文。

## 选择智能组件

- 智能检索（推荐）使用 EmbeddingGemma 2，分别为文字和预览图建立索引。组件包约 1.87 GB，解包约 1.91 GiB。装这一项就能使用中英文检索和图搜。平时查找用 CPU，模型在本地运行。
- 补充图片说明（选装）使用 Qwen3-VL 2B。组件包约 1.95 GB，解包约 1.84 GiB。名字太简单时，可以让它看图补充线索。它在建库时运行，增加等待时间。描述可能有误，也可能让结果变差。选择深度排序不会自动安装它。开启自动建库后，先建立基础索引，随后补充说明。生成说明期间可用基础索引搜索。切换组件时需要重新连接本机核心。
- 独显加速（选装）需要兼容的独显和驱动。安装后另行选择加速建库，使用 UE 或编译程序时会让出资源。不开启也可以建库。
- 下载暂停后可以关窗。再次确认会检查上次的完整分块，无法续传的站点可能从头发送。选装组件时可以从本机选择或拖入文件。清理已验证的下载缓存不会卸载组件。
- 建库须另保留 80 GiB 磁盘空间。准备时间取决于预览数量、硬件和系统负载，大库可能需要数小时或更久。查看后台任务中的阶段、等待原因和已完成数量。手动暂停后需自行继续。

## 查找和管理

- 链接一个总目录，等待首批结果。打开「资产包」看封面和组成。在「管理」中暂停、改名、排除、拆分、合并或撤销。新增文件需先复制完成，必要时可手动重扫。
- 保留模型与相对依赖。支持静态 glTF 2.0 / GLB、OBJ / MTL、部分 FBX 7.x 和常用 PNG、JPEG、TGA、EXR、HDR。可对照尺寸、指定未知单位及查看配套贴图。复杂压缩、骨骼与动画可能不受支持。模型读取限主件 48 MiB、累计 96 MiB、50 万个三角形。

- 查看检索模式前先确认智能检索组件已启用。缺少组件时，从本机选择 Shijing-Search-2.sjpack。
- 点搜索框旁的模式按钮，在名称、快速与深度之间选择。试试「旧木椅」、英文描述，或从一张参考图开始。可修改外观要求，添加类型、尺寸和排除条件。检索可能遗漏或误排，尤其是复杂排除和整件与部件的判断。
- 先完成的批次可以先搜。「已可搜索 120 / 500 件」表示目前只有 120 件参与智能搜索。没找到时可以按名称查找或等覆盖扩大。暂停保留已核实的进度，重开需重新核对来源和索引。
- 缺图物件仍可能按文字找到。确认物件的原图、类型、来源和实际参数。没搜到时试试名称，检查目录范围和任务进度。
- 暂停来源会保留进度和文件夹范围。想改成只链接一个子目录，先解除父目录的链接，再单独确认子目录。解除不会删除原件。重连前请核对目录。

## 选材与工程

- 在详情中登记「来源与许可」，按文件或整包分别核对。通过「关联与版本」比较相似文件、关联和撤销。历史记录不能找回丢失的原件。只读扩展仅接受本机 .sjcheck 数值规则，安装后需另行启用。
- 打开「制作台」，核对规范、命名和依赖。贴图打包需指定来源通道、Alpha 和方向。确认预览与使用权限后，才在资料库的 WorkshopCopies 新建目录。支持部分 glTF、OBJ 的外链重写。UE 包与带外链的 FBX、GLB 只列建议。每批最多 32 件输入，128 个输出文件，合计 128 MiB。
- 通过「记录与恢复」核对、继续、撤回或恢复。撤回将本批移入保留区。内容有变或目标被占用时保留现场。不要直接修改工作区内的文件。

- 先将候选加入选材篮，比较两到四件，确定后保存场景方案。重开可继续查看。收藏、选材与更正可在允许时撤销本窗口最近一次操作。
- 选取已有工程描述文件只做静态依赖预查。检查缺失、冲突和未知项。当前版本不会替你导入 UE、安装插件或修改目标工程。

## 关闭、卸载与回退

- 关闭窗口前确认任务已保存。升级前建立并核对备份，保留原程序、资料、组件与原始资产。新版安装到独立目录。先在副本上操作。
- 从旧版升级请新建独立资料库，重新链接素材。在首次授权页可从旧库复用兼容组件。原有方案和收藏保留在原版。
- 重新运行对应的安装器，选「卸载」，确认该版安装位置。程序移入保留区，用户资料和新增文件保留。便携版不运行安装卸载，请先核实资料位置。
- 回退时退出新版，从旧位置运行旧程序，使用配套资料和组件。不要让旧程序写入新版资料。隐私、第三方条款与更新说明见 Notices。

## Quick start

1. Check the source and checksums before installation. Run Shijing-Setup.exe, confirm the folder and open Shijing. For portable use, extract all of Shijing-win-x64.zip into a writable folder and open Try/Shijing.Wpf.exe. No developer tools, Python setup or separate .NET 10 installation are needed.
2. Choose storage for a new library or a verified library from this version. Keep your library separate from your asset folders and projects.
3. Start with names or review the terms and enable Smart Search for Chinese, English, mixed queries and reference images. Confirm to get runtime files from GitHub Releases and PyPI and model weights from ModelScope or Hugging Face. Automatic tries ModelScope first. You can also use a local Shijing-Search-2.sjpack or reuse a previous library. Each new download requires confirmation.
4. In Sources, choose an asset folder, review it and confirm the link. Browse while indexing. Press F1 for help. Use the language button to switch languages.

## Choosing components

- Smart Search (recommended) uses EmbeddingGemma 2 to index both text and previews. The pack is about 1.87 GB, or 1.91 GiB extracted. This alone supports bilingual and image search. Queries use your CPU locally.
- Image descriptions (optional) uses Qwen3-VL 2B. The pack is about 1.95 GB, or 1.84 GiB extracted. It can add clues when names are brief. It runs during indexing and takes extra time. Captions can be wrong and may make results worse. Choosing Deep ranking will not install it. Automatic indexing finishes the base first. You can keep searching while captions are generated. Changing components reconnects the local core.
- GPU acceleration (optional) needs compatible hardware and drivers. Select it separately for indexing. Work yields to UE and compilation. CPU indexing is available without it.
- After pausing a download, close the window if needed. Confirm again to verify and resume completed blocks. Some hosts may restart the file. You can also choose or drop a local pack. Clearing verified download data does not uninstall components.
- Keep an additional 80 GiB free for indexing. Time depends on previews, hardware and system load. Large libraries can take hours or longer. Check Tasks for progress and wait reasons. Resume manually after a manual pause.

## Search and sources

- Link a parent folder once. Open Asset packs for covers, counts and controls. Pause or edit individual packs and review automatic changes. Wait for copying to finish before rescanning.
- Keep relative dependencies together. Static glTF 2.0 / GLB, OBJ / MTL, selected FBX 7.x meshes and common still PNG, JPEG, TGA, EXR and HDR files are supported. Complex compression, skins and animation may be unavailable. Model limits are 48 MiB per primary file, 96 MiB total and 500,000 triangles.

- Check that Smart Search is enabled. If missing, choose Shijing-Search-2.sjpack from this computer.
- Use the control beside the search box for names, Fast or Deep. Try “worn wooden chair”, a Chinese description or a reference image. Refine the look or filter by type, dimensions and exclusions. Complex exclusions and the distinction between parts and whole objects can be unreliable.
- Search starts with completed batches. “120 of 500 searchable” means the other 380 items are still waiting. Try names or wait for more coverage. A pause keeps verified progress. Reopening checks the source and index again.
- Items without previews may still match text. Check the original, type, source and dimensions. If a result is missing, try names and check the folder scope and indexing status.
- Pausing keeps progress and folder scope. To link only a subfolder, unlink its parent and confirm the subfolder separately. Originals stay in place. Review the folder before reconnecting.

## Picks and projects

- Record source permissions and link related versions in Details. Duplicate suggestions never remove originals. History is evidence, not a file backup. Optional local .sjcheck rules must be explicitly enabled.
- Open Workshop to review project policy, names and dependencies. Check channel inputs, alpha and direction. Only after confirming permissions and the preview will it create a new directory in WorkshopCopies. Selected glTF and OBJ references can be rewritten. UE and externally linked FBX or GLB files are suggestions only. Each batch has a limit of 32 inputs, 128 output files and 128 MiB.
- History lets you review, resume, withdraw and restore intact batches. Withdrawal moves a batch to a holding area. Preserve the workspace if the contents or destination have changed.

- Add candidates to your basket, compare two to four items, confirm choices and save a scene plan. Reopen the plan to continue. Undo the most recent eligible change to picks, favorites or corrections in this window.
- Choose a project descriptor for read-only dependency preflight. Check missing, conflicting and unknown items. This version does not import assets, install plugins or change the target project.

## Closing, uninstalling and going back

- Check task progress before closing. Before an upgrade, create and verify a backup. Keep the original program, data, components and assets. Install separately and work on a copy.
- Start with a separate new library and relink folders. Reuse compatible components if available. Keep old plans and favorites in the original version.
- Rerun the matching installer, choose Uninstall and confirm the location. Program files are retained separately. Library data and extra files are preserved. For portable use, check your library location before moving anything.
- Close the new version, start the previous program from its own folder and use its matching library and components. Keep earlier versions away from newer data. See Notices for privacy, terms and changes.
