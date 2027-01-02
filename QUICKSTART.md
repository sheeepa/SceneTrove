# 第一个资料库 / Your first library

**全新安装。** 从 Shijing 版本切换时，先完成未决任务、退出并独立备份旧库、原件和工程。安装版可先在 Windows「已安装的应用」卸载旧程序，再安装 SceneTrove。便携版完整解压到新目录。新建资料库，重新链接原件、配置模型并为 MCP 重新授权。旧库、标签、索引、设置和宿主回执不会自动迁入。不要改名套用旧库或覆盖旧工程，回退时使用匹配的旧程序和旧备份。

**Fresh installation.** Coming from Shijing? Finish pending work, exit and back up the catalog, originals and projects separately. You can uninstall the old app in Windows Installed apps before installing SceneTrove. Extract portable builds to a new folder. Create a new library, relink originals, set up models and authorize MCP again. Catalogs, tags, indexes, settings and editor receipts do not transfer automatically. Keep old projects separate. Never rename a library marker to force it open. To roll back, use the matching old app and backup.

[首页](README.md) · [English overview](README.en.md) · [问题处理](FAQ.md)

## 用两件物品试一遍

准备一个只含你有权使用的图片和静态模型的小文件夹，再准备一个空的本机目录作为资料库位置。取回原件时使用第三个目录，便于比较文件。

1. **预发行版（未签名）**。Windows 可能显示未知发布者或阻止运行。请从 `sheeepa/SceneTrove` 的 Releases 页面核对版本与 SHA-256。校验值只能比对文件内容，无法证明发布者身份。保持系统防护开启，来源存疑或系统阻止时请停止。首次评估可将便携 ZIP 完整解压，保留 `Portable.json`，打开 `App\SceneTrove.Avalonia.exe`。
2. 选空目录创建资料库。点击「链接目录」，检查范围后选刚才的素材文件夹。原件仍在原位。若需要一份可脱离原位置的副本，选择「收集文件」并预览复制清单。
3. 在「全部物件」中按 Ctrl+F 输入部分文件名，回车查询。单击物件，核实原名、类型和位置。没有尺寸的文件不会通过明确的尺寸上限。
4. 选择静态模型，打开三维查看器。拖动旋转、滚轮缩放、F 复位。查看材质槽与依赖，检查是否缺少贴图。在图片查看器中可以切换通道。
5. 将两个物件加入选材篮。先导出一件原件到新位置，核对文件大小和内容，再尝试包含依赖的导出。
6. 正常关闭并重新打开该库，确认可以检索。换版本前另做备份。需要移动原件时，先核对迁移 ZIP 的文件列表并在空位置验证恢复。

## Try two assets

Use a small folder containing an image and a static model that you may use. Keep separate empty folders for the library and the export so you can compare the copies.

1. **Unsigned release.** Windows may show an unknown publisher or block the app. Check the version and SHA-256 against Releases in `sheeepa/SceneTrove`. A hash checks file contents only. It cannot identify the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file. For portable use, extract the whole ZIP, keep `Portable.json` and launch `App\SceneTrove.Avalonia.exe`.
2. Create the library. Choose **Link folder** and check the folder you authorize. The files stay in place. Use **Collect files** to preview a separate managed copy when needed.
3. Open **All assets**, press Ctrl+F, type part of a filename and press Enter. Check the original name and type. A missing measurement cannot satisfy a size limit.
4. Open a supported model in the 3D viewer. Drag to orbit, use the wheel to zoom and press F to reset. Inspect slots and missing textures. Try the image viewer's channel controls.
5. Add both items to the basket. Export one original to the empty destination, compare the bytes, then review an export with dependencies.
6. Close and reopen the library. Make an independent backup before updating. For a move, inspect the migration ZIP and verify restoration in a fresh location.

[校验与安装 / Installation](guide/Acceptance.md) · [中文指南](guide/Guide.zh.md) · [English manual](guide/Guide.en.md) · [恢复 / Recovery](guide/Recovery.md)
