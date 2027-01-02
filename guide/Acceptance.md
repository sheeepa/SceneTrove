# 安装与使用自查 / Installation and use checklist

**1.1.0-beta.1 · 未签名预发行版**　拾景可以按已连接 UE 工程搜索，按 Alt+B 选中已有资产，也可以从内容浏览器返回资产或资产包。新增本地规则识别资产包、分项授权的 MCP 操作和工程搜索范围。建议解压到新目录并新建测试库，保留正式版和独立备份。

**1.1.0-beta.1 · Unsigned prerelease**  Search a connected UE project, press Alt+B to select saved assets and navigate back to an asset or pack. This beta adds local pack detection rules, granular MCP grants and project-scoped search. Use a fresh directory and test library. Keep the stable build and independent backups.

**全新安装。** 从 Shijing 版本切换时，先完成未决任务、退出并独立备份旧库、原件和工程。安装版可先在 Windows「已安装的应用」卸载旧程序，再安装 SceneTrove。便携版完整解压到新目录。新建资料库，重新链接原件、配置模型并为 MCP 重新授权。旧库、标签、索引、设置和宿主回执不会自动迁入。不要改名套用旧库或覆盖旧工程，回退时使用匹配的旧程序和旧备份。

**Fresh installation.** Coming from Shijing? Finish pending work, exit and back up the catalog, originals and projects separately. You can uninstall the old app in Windows Installed apps before installing SceneTrove. Extract portable builds to a new folder. Create a new library, relink originals, set up models and authorize MCP again. Catalogs, tags, indexes, settings and editor receipts do not transfer automatically. Keep old projects separate. Never rename a library marker to force it open. To roll back, use the matching old app and backup.

## 核验来源与完整性

从同一发行版本取得 `ReleaseManifest.json` 和 `SHA256SUMS.txt`。确认架构为 Windows x64，版本号与 `VERSION` 一致。来自未知来源的包即使附带相同摘要也不能证明发行者。**预发行版（未签名）**。Windows 可能显示未知发布者或阻止运行。请从 `sheeepa/SceneTrove` 的 Releases 页面核对版本与 SHA-256。校验值只能比对文件内容，无法证明发布者身份。保持系统防护开启，来源存疑或系统阻止时请停止。

安装、升级、修复及卸载未在干净 Windows 系统实测。建议先用便携版和独立测试库，保留原件与资料库备份。

可在下载目录中用 PowerShell 核对准备使用的一份包。安装版将第一行的文件名换成 `SceneTroveSetup.exe`。

```powershell
$file = 'SceneTrovePortable.zip'
$hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
$expected = Get-Content -LiteralPath 'SHA256SUMS.txt'
if ($expected -cnotcontains "$hash  $file") { throw 'Checksum mismatch' }
```

ZIP 本身用发行校验表核实。核对后请完整解压。启动后打开「更多 → 版本与恢复 → 核对程序文件」。此操作检查本地清单所列文件，不检查个人资料，不替代发行者核验。

## 第一次运行与更新

- **安装版**　为当前用户安装，开始菜单入口与可选桌面快捷方式只启动相应版本。需要桌面快捷方式可在下载目录运行 `.\SceneTroveSetup.exe SceneTroveDesktop=1`。从「设置 → 应用 → 安装的应用」卸载。保留用户数据、原件、模型和工程。
- **便携版**　选择新的可写目录完整解压。不移动单个 EXE，不向 App 中放入个人文件。保留旧版的 UserData、Cache、Models 和配套资料库。升级建议在新目录启动并明确选择兼容库。确认可恢复后再处理旧程序。
- **换版前**　暂停任务，核实未完成的外部写入，退出所有使用该库的程序，另存独立备份。旧库升级后如需回退，用旧程序在另一空目录恢复旧备份。程序版本回退不会撤销工程导入或磁盘复制。
- **外部入口**　关闭旧连接。启用 MCP 时重新核对桌面旁边的 SceneTrove.Mcp.exe 路径及授权。插件在独立工程内管理，主程序升级不会更新宿主插件。
- **自查**　用新建试用库链接一份小目录，按名查找并取回一件原件，确认导出副本。退出、重开后复核记录和来源，再处理实际资料。

## Verify before use

Obtain `ReleaseManifest.json` and `SHA256SUMS.txt` from the same trusted release. Check Windows x64 and the version in `VERSION`. In PowerShell, run the block above for the portable archive or substitute `SceneTroveSetup.exe`. A checksum establishes content integrity only. **Unsigned release.** Windows may show an unknown publisher or block the app. Check the version and SHA-256 against Releases in `sheeepa/SceneTrove`. A hash checks file contents only. It cannot identify the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file.

Installation, upgrade, repair and uninstall have not been exercised on a clean Windows system. Start with the portable ZIP and a separate test library. Keep backups of originals and libraries.

Extract the entire ZIP. In **More → Version and recovery**, check the application files against the local payload manifest. This excludes personal data.

- **Installer.** Install for the current user. To request the optional desktop shortcut, start `.\SceneTroveSetup.exe SceneTroveDesktop=1`. Remove it through Windows Settings → Apps → Installed apps. Keep libraries, models, backups and original files.
- **Portable.** Use a fresh, writable folder with the portable marker. Keep all support files beside the executable. Retain the old UserData, Cache and Models folders. Open an existing compatible library explicitly. Verify recovery before retiring the prior program.
- **Before updating**, pause work, reconcile outstanding receipts, close connections and back up independently. Restore a pre-upgrade backup to a new folder to return to an earlier library format. Restoring metadata cannot undo project imports or file copies.
- **Clients and add-ons.** Update client command paths to the matching SceneTrove.Mcp.exe, reconnect and check authorization. Manage host add-ons separately.
- **First check.** Link a small folder to an empty library, search by name, export one original, compare its bytes and reopen the library before trusting important work.
