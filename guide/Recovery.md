# 恢复与回退 · Recovery

**全新安装。** 从 Shijing 版本切换时，先完成未决任务、退出并独立备份旧库、原件和工程。安装版可先在 Windows「已安装的应用」卸载旧程序，再安装 SceneTrove。便携版完整解压到新目录。新建资料库，重新链接原件、配置模型并为 MCP 重新授权。旧库、标签、索引、设置和宿主回执不会自动迁入。不要改名套用旧库或覆盖旧工程，回退时使用匹配的旧程序和旧备份。

**Fresh installation.** Coming from Shijing? Finish pending work, exit and back up the catalog, originals and projects separately. You can uninstall the old app in Windows Installed apps before installing SceneTrove. Extract portable builds to a new folder. Create a new library, relink originals, set up models and authorize MCP again. Catalogs, tags, indexes, settings and editor receipts do not transfer automatically. Keep old projects separate. Never rename a library marker to force it open. To roll back, use the matching old app and backup.

## 先保护现有内容

1. 停止新提交，保存未完成操作号、回执和源文件。退出前暂停索引，完成或核实对外写入，再关闭客户端连接和程序。不要用新操作号重试未知的交付。
2. 在旧程序中创建独立备份并核实可读性。保留旧程序、旧库、来源目录、手选封面、项目、回执和可选模型。把唯一一份数据与程序目录分开。
3. 每个版本用新的本机目录。先用外层 SHA256SUMS.txt 核对安装包和 ZIP。解压后用 Payload.sha256 复核共用载荷。Portable.json 只用于便携版。校验摘要无法代替发行签名。

| 现象 | 处理及核对 |
|---|---|
| 启动或更新中断 | 退出两份程序。保留新旧目录，在新位置重新解压核验过的整包。先用空白试用库启动。 |
| 资料库占用或身份冲突 | 在另一窗口完成保存并正常退出。不要删除锁文件或改库标识强行打开副本。 |
| 升级失败、封面或附件不齐 | 保留失败库和备份。在空目录恢复完整快照，核实封面、资料库身份和选材，再重新授权。格式 1–3 升至 4 前先备份。切勿原地降级。 |
| 原件盘离线 | 只使用已授权缓存。恢复原位置或核对新位置后重新关联。信息不全时不要批量移除。 |
| 需要原件 | 资料库备份不含全部源文件。使用经核实的来源，或恢复含所选原件与依赖的迁移 ZIP。清单外的原件须从原存储找回。 |
| 可选模型失效 | 停用推理，按原名和已知属性取回。仅在相同授权和兼容模型空间下切回旧索引，必要时再重建。 |
| 工程交付响应丢失 | 核实操作号、目标和实际对象。只复制、模拟、保存和重开是不同阶段。保留独立工程、相邻回执和已导出的文件。变更或复用的对象不可按本批新增撤回。 |
| 返回旧版 | 用旧程序和配套旧库或升级前的独立备份。保留新库及操作历史。库回退不会撤销外部复制、导入或回库。 |

## Restore safely

Stop new work and preserve operation IDs, files, projects and receipts. Resolve pending external writes before closing the app. Disable AI client access and stop indexing. Keep an independent, readable backup made before upgrading. Keep the old application and its matching data together.

- Check the installer and ZIP against SHA256SUMS.txt. Check the common payload against Payload.sha256. Keep the portable marker with its own edition. These hashes cannot authenticate the publisher.
- After a failed update, retain both directories. Extract the complete verified ZIP into an empty directory and try a new test library first. Do not remove lock files or change a library ID to force a second writer.
- Restore a complete snapshot into a new location and check covers, attachments and selection records. Approve clients again. Keep a backup before migrating formats 1–3 to 4. Never downgrade a live library in place.
- A library backup does not include every source. Restore selected originals and dependencies from a verified migration ZIP or reconnect the original storage. Treat unavailable sources as offline until verified.
- Disable optional inference to search by name and attributes. Switch back only to an authorized, compatible index. Rebuild derived data when necessary.
- If a delivery response is lost, verify the original operation, project and objects. Keep project files and companion receipts together. Preserve reused and changed objects. Restoring the library cannot undo external work.
- To return to an earlier candidate, open its matching library or restore its pre-upgrade backup independently. Keep the newer data available for reconciliation.

## 宿主导入与资料库分开恢复 / Host and library recovery

1. 先关闭发送方，保留原始归档、操作号、宿主工程、插件目录和回执副本。检查当前会话有没有未完成的保存。避免同时运行两个写入者。
2. UE 的 intent.json 只说明准备执行。saved.json 对应已保存结果，重开验证后才生成 reopened.json。仅有意图或包不齐时保留现场，核对实际映射和依赖。不要通过删除日志、改名或重新发送来猜测结果。
3. Blender 需把 .blend 和相邻的 .blend.scenetrove 文件夹一同保留。重新打开后核实对象、引用与打包图片。已修改、复用或后续引用的对象要保留。
4. 若需整体恢复，关闭宿主，在新位置打开导入前独立副本。资料库中恢复历史记录不会修改宿主。除非已核实工程和全部引用，切勿手动清除原生包。

Close the sender and keep the archive, operation IDs, project and receipts together. Check for pending saves. An intent alone does not establish a completed UE import. Keep incomplete operations for inspection. Retain the Blender file with its adjacent receipt folder. Preserve changed, reused and referenced resources. Restore the pre-import project backup to a separate location. Library recovery leaves the host untouched.

## 连接中断和原生多选 / Interrupted connections and native batches

连接关闭、过期或工程切换后，先比对原操作号、工程文件、保存记录和摘要。保留原交接目录。不要把旧清单移动到新连接，或重发未核实的批次。原生回库只收集已完成的 Returned/Content。请保留未完成的 Returning 目录供排查。检查重名件时，比较完整包路径和摘要。旧版若无法识别新清单，请使用对应版本核实原操作。

If the receiver closes, expires or changes project, check the original operation ID, project file, saved record and digests. Keep the original exchange folder. Never transplant a manifest into a new connection or repeat an unverified batch. Collect only completed Returned/Content folders. Preserve partial Returning directories for inspection. Compare the full mount and digest for duplicate names. Use the matching version to reconcile a transfer unknown to an earlier build.
