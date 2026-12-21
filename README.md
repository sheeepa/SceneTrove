<p align="center"><img src="docs/images/shijing.png" width="100%" alt="拾景 Shijing · 本地资产管理与智能搜索"></p>

<p align="center"><strong>把散落的模型、贴图和 UE 资产包放进同一个图库。</strong><br>链接一个总目录，按图挑选，用中英文或参考图查找。选定之后，再为项目准备副本。</p>

<p align="center"><a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Shijing-Setup.exe"><img width="342" src="docs/images/setup.png" alt="下载拾景 beta.15 Windows x64 安装版，约 79 MB"></a></p>

<p align="center"><a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Shijing-win-x64.zip">便携版 ZIP</a>　·　<a href="docs/guide/START.md">安装图解</a>　·　<a href="docs/guide/MANUAL.md">产品手册</a>　·　<a href="docs/guide/EN.md">English</a></p>

<p align="center"><sub>Windows x64 公开测试版 · 未签名 · 基础浏览无需 AI · 智能搜索按需下载，约 1.87 GB</sub></p>

[![拾景 beta.15 直接读取九件 glTF 模型，右侧展示所选休闲椅的预览、尺寸和来源](docs/images/gallery-15.png)](docs/images/gallery-15.png)

<sub>拾景 beta.15 实际界面。预览由拾景读取 <a href="docs/guide/CREDITS.md">Poly Haven 的九件 CC0 模型</a>后生成。安装包不含示例素材。</sub>

## 第一次使用，只需一个安装文件

1. **[下载 Shijing-Setup.exe](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Shijing-Setup.exe)**，运行后确认位置。无需下载源码、安装 Python 或配置 .NET。使用便携版请完整解压，打开 `Try/Shijing.Wpf.exe`。
2. **新建一个空资料库**，放在素材目录和 UE 工程之外。首次可以跳过智能搜索。
3. **点「仅链接目录」**，选择一批已经解压的素材。打开「资产包」看封面，或到「全部物件」输入文件名。原件留在原目录。

> **从 beta.14 升级**　先备份并保留旧版和旧库。请给 beta.15 新建资料库，重新链接素材。可以复用兼容的智能组件。旧版收藏、备注和场景方案请保留在旧库中。[升级与回退](docs/native/LIGHT_CHANGES.md)

## 链接一次，按包逛、跨包找

拾景会识别总目录中的资产包，生成封面并统计内容。软件运行时会检查新增文件。遇到分组不合适的目录，可以手动拆分、合并、改显示名或排除子目录。暂停会保留进度和范围。

| 想做什么 | 在拾景中怎么做 |
| --- | --- |
| 找一件忘了文件名的道具 | 开启智能搜索，输入「黑色坐垫的木扶手椅」、英文描述或一张参考图 |
| 看模型和贴图 | 浏览 UE、glTF / GLB、OBJ / MTL、部分 FBX 静态模型和 PNG、JPEG、TGA、EXR、HDR |
| 选出适合场景的物件 | 比较 2 至 4 件，核对尺寸、来源和材质，再保存主选、备选和理由 |
| 分清不同版本和许可 | 登记来源，查看实际引用、关联文件与相似项。由你确认是否分组 |
| 为项目准备素材 | 制作台检查规格、打包贴图通道、预览命名和依赖变化，确认后生成新副本 |

## 两把椅子，哪把放得下？

河畔咖啡馆的窗边只有 90 厘米宽。点开对比，棕色休闲椅宽约 101 厘米，黑色扶手椅约 82 厘米。保存选材决定后，打开制作台核对面数和材质槽。

<p align="center"><a href="docs/images/chairs-15.png"><img src="docs/images/chairs-15.png" width="35%" alt="对比两件 glTF 模型的宽度和三角形数"></a> <a href="docs/images/workshop-15.png"><img src="docs/images/workshop-15.png" width="62%" alt="制作台核对尺寸、贴图引用和命名建议"></a></p>

[跟着做一次选材](docs/guide/WORKFLOW.md) · [制作台教程](docs/guide/WORKSHOP.md) · [格式和功能边界](docs/guide/FEATURES.md)

**UE 工程只读。** 拾景可以预查依赖、缺失和冲突，给出材质建议。它不会启动编辑器、自动导入或改写已有工程。

## 智能搜索怎么装？

浏览、比对、保存方案和制作台都能离线使用。启用智能搜索时，拾景会说明下载内容并请求确认。运行文件来自 GitHub 和 PyPI，模型可选魔搭或 Hugging Face。无需手动拼装下载文件。检索使用本机 CPU，建库需额外保留 **80 GiB** 可用空间。图片说明约 1.95 GB，单独选装，普通图搜无需安装。

[发行页与附件](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.15) · [SHA-256](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/SHA256SUMS.txt) · [下载与使用问题](docs/guide/FAQ.md) · [隐私说明](docs/native/LIGHT_PRIVACY.md)

## 反馈与开发

[提交反馈](https://github.com/sheeepa/Shijing/issues/new/choose) · [已有问题](https://github.com/sheeepa/Shijing/issues) · [路线图](docs/guide/ROADMAP.md) · [更新日志](CHANGELOG.md) · [贡献指南](CONTRIBUTING.md) · [私密安全报告](SECURITY.md)

反馈时请隐去私人路径、授权凭证、项目素材和原始日志。本版未完成独立净机和完整公网下载验收。请按设备安全策略操作。

[构建源码](BUILD.md) · [编写只读检查包](examples/checks/Guide.md) · [Apache-2.0](LICENSE) · [NOTICE](NOTICE) · [品牌与图标](TRADEMARKS.md) · [第三方依赖](DEPENDENCIES.md) · [许可及对应源码包](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Third-Party-Notices.zip)

拾景自有代码按 Apache-2.0 开源。官方品牌与图标相关权利保留，截图中的官方标识用于介绍产品。第三方组件沿用各自许可。
