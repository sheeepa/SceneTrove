# 拾景 Shijing · 1.0.0-beta.14 · 轻量版

## 本版变化

- GitHub 仅提供程序、运行环境与配套文件。三个权重文件从官方源分开获取，校验后自动组合。兼容已有 .sjpack。

- 安装器和便携版包含 Windows x64 程序和 .NET 10 运行环境。模型与推理环境单独提供。授权后优先启用 EmbeddingGemma 2，Qwen 图片说明和独显加速各自选装。
- 新库分批开放搜索。补充图片说明时沿用基础索引。停用后不再读取增强结果，必要时会重新核验基础索引。手动回到上一版索引会暂停自动更新，可自行重开。
- 旧版授权不会代替新同意。已有资料、组件和手动暂停状态应在新版本确认。发行材料与本地候选分开保存。此公开测试版未签名。

## 升级与返回

- 在来源与备份中核对资料位置，备份并检查成功记录。保留对应程序和离线包。关闭所有拾景窗口，新版安装到新位置。
- 从 .12、.13.preview 或 .13 升级时，请用新安装器选择「从已关闭的旧原生版复制 LibraryData」，或从本机核验备份恢复。只在新副本上使用新版本。不要把新程序解压到旧目录。便携版建议新建资料库。无法核对原账户设置时需重新选择，旧同意不会代替新确认。
- 旧库中已经安装过对应版本的智能检索时，点「从旧资料库复用」，选择旧 LibraryData。程序只校验并复制该项组件，原文件保留。图片说明和独显在组件中心分别操作。用已下载的 .sjpack 也可以安装。需要为复制件和新索引留出空间。
- 回退时关闭新版，再从旧位置打开旧库。卸载使用同一安装包并确认目标。移出的程序在 Retained- 开头的目录中，仍占用磁盘。不要手工合并数据库或在旧版中打开新版资料。

## What changed

- GitHub supplies the app, runtimes and supporting files. Three weight files are fetched from the model providers and verified before local assembly. Existing .sjpack files remain compatible.

- Setup and portable packages include the Windows x64 app and .NET 10 runtime. AI files are separate. After consent the app starts with EmbeddingGemma 2. Captions and GPU acceleration are optional.
- New libraries open for search in batches. Captioning keeps the base index available. Disabling captions stops using enhanced results and may require a base index check. Rolling back an index pauses automatic updates until you turn them on again.
- Older consent does not enable new features. Verify your library, components and paused tasks. This public beta is unsigned.

## Upgrading and returning

- Check your library location, create and verify a backup, and retain the matching app and offline packs. Close all windows. Install separately.
- For .12, .13.preview or .13, use the new installer to copy a closed LibraryData folder or restore a verified local backup. Only use the copy with the new version. Never extract over a previous installation. Start with a new library for portable use. Settings may need confirmation. Older consent does not apply.
- Select Reuse from a library and choose the old LibraryData to copy and verify compatible Smart Search files. Repeat separately for captions or acceleration in Components. The original stays in place. You can also install from a .sjpack. Allow space for the copies and new indexes.
- To return, close this version and use your previous library with the original app. Uninstall with the same installer and verify the destination. Files in the Retained- folder still use space. Never merge databases by hand or open a newer library with an older app.
