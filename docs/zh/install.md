# 安装、换版与卸载

> Windows 11 x64 预发行版，未签名。Windows 可能显示未知发布者。保持系统防护开启，来源不清、校验失败或系统阻止时停止。

## 准备空间和程序包

基础运行环境随程序提供，无需系统 Python。用独立的本机目录。创建新库时，所选位置所在卷须至少有 80 GiB 加 256 MiB 可用空间。这里的 80 GiB 是安全余量，程序不会预分配这部分空间。原件、工作副本、迁移包和模型另计。

从可信渠道取得同版附件和独立核对的 SHA256SUMS.txt 摘要。在下载目录使用 PowerShell，先比对校验表自身，再将所选程序的结果与表中同名行逐字比较。仅运行已下载文件对应的命令。摘要一致仅说明文件内容一致，不能证明发行者身份。

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\SHA256SUMS.txt
Get-FileHash -Algorithm SHA256 -LiteralPath .\SceneTrovePortable.zip
Get-FileHash -Algorithm SHA256 -LiteralPath .\SceneTroveSetup.exe
```

## 从旧版切换

**全新安装。** 从 Shijing 版本切换时，先完成未决任务、退出并独立备份旧库、原件和工程。安装版可先在 Windows「已安装的应用」卸载旧程序，再安装 SceneTrove。便携版完整解压到新目录。新建资料库，重新链接原件、配置模型并为 MCP 重新授权。旧库、标签、索引、设置和宿主回执不会自动迁入。不要改名套用旧库或覆盖旧工程，回退时使用匹配的旧程序和旧备份。

## 版本、数据与恢复

- **便携版**　完整解压 SceneTrovePortable.zip 到新目录。保留 App 旁的 Portable.json。UserData 保存设置和默认库，Cache 用于本机推理临时数据，Models 为新库的可选组件位置。你可以另选资料库和已经核验的模型。不要删除正在使用的模型或共享组件。
- **安装版**　运行 `SceneTroveSetup.exe`，为当前用户安装到 `%LOCALAPPDATA%\Programs\SceneTrove-beta\1.1.0-beta.1`。从开始菜单启动。安装器默认不创建桌面快捷方式，需要时可在启动安装包时传入 `SceneTroveDesktop=1`。设置、默认资料库、缓存与模型位于 `%LOCALAPPDATA%\SceneTroveCandidates\1.1.0-beta.1` 的独立子目录。此位置与旧版独立。
- **核对文件**　外层 ReleaseManifest.json 列出构建和限制，SHA256SUMS.txt 覆盖交接文件。两份包中的 Payload.sha256 列出共用文件。「更多 → 版本与恢复」可检查程序与指南，并预览诊断 JSON。核对版本、运行方式和系统架构后，可选择独立目录保存。没有自动上传或在线更新。
- **更换版本**　停止任务并核对未决回执，关闭连接和程序。保留原程序、资料库和模型位置，先在新目录核对整包。切换中断时保留两处内容，确认实际完成的步骤后再继续。需要回退到旧版时，使用旧程序和升级前的独立备份。不要用旧程序覆盖升级后的库。
- **移除**　安装版使用 Windows 已安装的应用入口。便携版保留 UserData、Models、Cache 和原有库，只处理经核对的程序文件。另一版本或库仍在使用的组件、个人编辑过的客户端配置及独立备份都要保留。宿主集成与主程序分开管理。

安装、升级、修复和卸载未在干净系统实测。建议首次使用完整便携版和独立小库。
