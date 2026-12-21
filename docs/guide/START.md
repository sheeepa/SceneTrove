[← 拾景主页](../../README.md)　 /　 [使用手册](MANUAL.md)　 /　 新手图解

# 第一次用拾景，先找到一件熟悉的物件

准备一台 Windows x64 电脑和一个已解压的小目录，里面可以放 UE 资产包，也可以放 glTF、GLB、OBJ 或支持的 FBX 文件。下方图库直接读取了 [Poly Haven 模型](CREDITS.md)。

## 1　只下载一个文件

<a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Shijing-Setup.exe"><img width="342" src="../images/setup.png" alt="下载 Windows x64 安装版，约 79 MB"></a>

- **推荐安装版**　核对文件名 `Shijing-Setup.exe`，运行后确认安装位置，点「打开拾景」。
- **需要便携版**　[下载 ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Shijing-win-x64.zip)，完整解压到可写目录，进 `Try` 文件夹运行 `Shijing.Wpf.exe`。不要在压缩包内双击。
- **已经装过旧版**　先看[升级与回退](../native/LIGHT_CHANGES.md)，给旧库留一份备份。

GitHub 上的绿色 Code 按钮和 Source code 压缩包用于开发。上面两个版本已经带齐桌面程序所需的 .NET 环境，无需另外安装 Python、UE 插件或手动下载运行包。

> 公开测试版未签名。若 Windows 提示未知发布者，请核对[项目发行页](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.15)与 [SHA-256 清单](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/SHA256SUMS.txt)。遇到设备策略阻止时，请联系管理员。

## 2　把资料库和原件分开放

新建一个空文件夹给拾景保存预览、索引、选材和备注。**不要选择原始 UE 工程或素材目录作为资料库。** 如果此时询问是否启用智能搜索，可以先跳过，用文件名确认图库是否正常。

## 3　点「仅链接目录」

首次使用点窗口中央的「仅链接目录」。例如 `Models` 下有座椅、灯具、摆件等子目录，可以只链接一次 `Models`。

![同一个总目录下自动发现的资产包与封面](../images/packs-15.png)

选择解压后的资产目录，确认范围后仅链接。原文件保留在原位。已有图库时，用右上角「链接目录」继续添加。请避免同时选择父目录和其中的子目录。

## 4　确认你能见到物件

![全部物件按预览排列。左边是已链接的来源，右上角可以调整缩略图大小](../images/gallery-15.png)

点左侧「全部物件」。看到预览后，在顶部选「名称路径」，输入一个已知文件名的片段，例如这里的 `Chair`。点开卡片，核对来源和尺寸。若没有结果，先清除筛选，再到「后台任务」看扫描是否完成。

## 5　想按样子找时，再启用智能搜索

阅读组件说明，选择来源并确认。首次约 1.87 GB，建立索引还要另留 80 GiB 可用空间。优先尝试魔搭，也可以选择 Hugging Face。基础索引分批开放，先完成的物件可以先搜。用「快速」试试一句描述，再点搜索栏的相机按钮试一张图。

不用额外安装图片说明组件。它只在建库时补充文字，普通图搜已经包含在智能搜索里。

**接下来**　[为河畔咖啡馆选座椅 →](WORKFLOW.md)　·　[下载或链接有问题](FAQ.md)
