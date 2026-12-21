<p align="center"><img src="docs/images/shijing.png" width="100%" alt="拾景 Shijing · Unreal Engine 本地资产管理与智能搜索"></p>

<p align="center"><strong>记得它的样子，忘了文件名？</strong> 用中文、英文或一张参考图，从自己的 UE 资产包里找物件。</p>

<p align="center"><a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-Setup.exe"><img width="342" src="docs/images/setup.png" alt="下载 Windows x64 安装版，约 78 MB"></a></p>

<p align="center"><a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-win-x64.zip">便携版 ZIP</a> · <a href="docs/guide/START.md">安装图解</a> · <a href="docs/guide/MANUAL.md">使用手册</a> · <a href="docs/guide/EN.md">English</a></p>

<p align="center"><sub>beta.14 未签名测试版 · 基础浏览无需 AI · 智能搜索另需约 1.87 GB</sub></p>

[![拾景图库。点开 Poly Haven 演示库中的棕色休闲椅，查看预览、尺寸和来源。](docs/images/detail.png)](docs/images/detail.png)

<sub>拾景 beta.14 实际界面 · <a href="docs/guide/CREDITS.md">Poly Haven</a> 模型离线渲染后用于演示，安装包不含素材。点击图片看原尺寸。</sub>

## 从找物件到定方案

**跨包找素材。** 把几个解压好的资产目录链接到同一个图库，按预览挑选，点开就能看到来源和已知尺寸。文件留在原目录。

**按画面找。** 试试「棕色皮质休闲椅」或 `brown leather lounge chair`。有气氛图时，截出想找的物件，用参考图找相似款，再加一句「换成木扶手和黑色坐垫」。搜索在本机运行。

**选哪一件，量一下再决定。** 河畔咖啡馆的窗边给座椅留了 90 厘米。两把椅子的缩略图看起来差不多大，点开对比才发现，棕色休闲椅宽约 101 厘米，黑色扶手椅只需 82 厘米。把黑色款存为主选，棕色款留给更宽敞的角落。

<p align="center"><a href="docs/images/compare.png"><img src="docs/images/compare.png" width="46%" alt="对比黑色扶手椅与棕色休闲椅的尺寸"></a> <a href="docs/images/plan.png"><img src="docs/images/plan.png" width="50%" alt="河畔咖啡馆方案的确定项、备选项和备注"></a></p>

[跟着做一次选材 →](docs/guide/WORKFLOW.md)　·　[查看所有功能与限制](docs/guide/FEATURES.md)

## 第一次打开拾景

1. **安装。** [下载并运行 Shijing-Setup.exe](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-Setup.exe)。无需下载源码、配置 Python 或另装 .NET。便携版请完整解压后运行 `Try/Shijing.Wpf.exe`。
2. **新建资料库。** 给拾景选一个空文件夹，和原素材分开放。先按名称浏览即可。想用中英文描述或图片查找，再确认启用智能搜索。
3. **链接一个小目录。** 点「仅链接目录」，选择已解压的 UE 资产文件夹。先搜一个熟悉的文件名。智能索引分批开放，在「后台任务」查看进度。

建智能索引请另留 **80 GiB** 可用磁盘空间。日常检索用 CPU。选装的图片说明另需约 1.95 GB，普通图搜无需安装。当前版本可只读预查 UE 工程依赖，不会导入或改写工程。

> **下载前请留意**　Windows 可能提示未知发布者。请核对[官方发行页](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.14)和 [SHA-256](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/SHA256SUMS.txt)，遵守设备安全策略。本版尚未完成独立电脑和公网全流程验收。升级前请[备份旧库](docs/native/LIGHT_CHANGES.md)。

## 帮助与反馈

遇到问题可以直接用中文描述。安装卡住时请选[安装与下载](https://github.com/sheeepa/Shijing/issues/new?template=01-install.yml)，找不到想要的物件时请选[搜索质量](https://github.com/sheeepa/Shijing/issues/new?template=03-search.yml)，无需上传资产。

| 想做什么 | 从这里开始 |
| --- | --- |
| 下载、安装、链接第一个资产包 | [新手图解](docs/guide/START.md) |
| 按图查找、比较并保存场景方案 | [河畔咖啡馆选材教程](docs/guide/WORKFLOW.md) |
| 管理来源、暂停建库、复用组件 | [产品说明书](docs/guide/MANUAL.md) |
| 下载中断、搜不到、想换子目录 | [常见问题](docs/guide/FAQ.md) |
| 了解本版能力和后续方向 | [功能与限制](docs/guide/FEATURES.md) · [路线图](docs/guide/ROADMAP.md) · [更新日志](CHANGELOG.md) |

[反馈问题或提出建议](https://github.com/sheeepa/Shijing/issues/new/choose) · [查看已有问题](https://github.com/sheeepa/Shijing/issues) · [参与贡献](CONTRIBUTING.md) · [私密安全报告](SECURITY.md)

公开反馈请隐去私人路径、项目素材和敏感信息。[隐私说明](docs/native/LIGHT_PRIVACY.md) · [中文与英文离线指南](docs/native/LIGHT_GUIDE.md)

## 开发与许可

[构建源码](BUILD.md) · [Apache-2.0](LICENSE) · [NOTICE](NOTICE) · [品牌与图标](TRADEMARKS.md) · [第三方依赖](DEPENDENCIES.md) · [许可及对应源码包](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Third-Party-Notices.zip)

拾景自有代码按 Apache-2.0 开源。官方品牌与图标相关权利保留，截图中显示的官方标识仅用于介绍产品。第三方组件沿用各自许可。
