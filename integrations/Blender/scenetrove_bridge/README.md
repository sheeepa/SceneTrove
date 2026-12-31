# 拾景 · Blender 资产交换 / SceneTrove for Blender

**集成预览**　模块、命令、归档和回执标识已更新。既有宿主实测记录来自更名前的版本。新插件仅完成源码和桌面协议核对，尚未在宿主内复验。请使用配套版本和独立测试工程。

**Integration preview**  Module, command, archive and receipt identifiers changed. Host results refer to earlier builds. This revision has source and desktop protocol checks only. Use the matching plug-in in a separate test project.

独立附件，适用范围为 Windows 上的 Blender 5.2.3 LTS。桌面安装器不会安装或启用它。请核对来源、版本、校验值和随附的源代码、许可。不要在已有制作文件、全局插件目录或公共账号配置中试验。

1. 使用独立的 Blender 用户配置，打开一个新建的空白资产文件。确认当前版本后，通过 Preferences → Add-ons 中的 Install from Disk 选择本地 ZIP。仅在该隔离配置中启用拾景。保存空白 .blend 到新目录。
2. 在拾景核对选区和使用权，创建 Blender 归档。初次试用选 PNG 或自包含的单网格静态 GLB。不要把多件模型、骨骼或外链贴图当作本版已验输入。
3. 使用 File → Import → 拾景，选择新归档内的 SceneTroveArchive.json。核实当前工程、数量、冲突和复用项。确认后保存资产数据块。请同时保留 .blend 与相邻的 .blend.scenetrove 文件夹。
4. 重开同一文件，在 Asset Browser 的拾景菜单核实结果。将 reopened.json 与原操作号对应，再在拾景中登记。主动回库时选择「添加到拾景」，先核实输出，再收集 Return 目录。若原对象或回执已变化，请停止并对账。
5. 仅在备份后对本批新增且未修改、无引用的物件尝试 Withdraw batch。复用项保留。停用时先断开连接，再在该隔离配置停用插件。不要删除工程和回执。

旧版已核实的运行范围为后台工厂配置的数据读写、保存、重开、复用、拒绝与受保护撤回。图形菜单、实际手拖和其他版本没有同等验证。

## English

Use a separate profile with Blender 5.2.3 LTS on Windows and an empty, newly saved asset file. Review the source and included licenses. In the isolated profile use **Preferences → Add-ons → Install from Disk**, select the local ZIP and enable the add-on for that profile only.

1. Export an approved PNG or self-contained single static mesh GLB archive from SceneTrove.
2. Use **File → Import → SceneTrove** and select SceneTroveArchive.json. Confirm the target and proposed new or reused items. Keep the saved .blend and the adjacent .blend.scenetrove directory together.
3. Reopen the same file. In the Asset Browser use the SceneTrove verification action. Reconcile reopened.json against the original operation before recording it in the desktop. Use the selected-assets action to return files, then review and collect the Return folder.
4. Back up first. Withdraw only additions that remain unmodified and unreferenced. Preserve reused assets. Disconnect before disabling the add-on in the isolated profile.

Earlier evidence covers factory-profile background operations. Interactive menus, physical drag and other Blender versions require separate verification.
