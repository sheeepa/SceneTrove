# 拾景 Shijing

**Windows 上的本地美术资产库** · [English](README.en.md) · [快速开始](QUICKSTART.md) · [常见问题](FAQ.md) · [隐私](guide/Privacy.md)

从几十个文件夹里找到一把椅子，转一圈看材质，确认尺寸和依赖，再把需要的模型与贴图一起取走。拾景保留你已有的目录结构，让你在一个窗口里完成这些事。

![拾景图库，右侧显示所选收音机图片的文件信息和取回操作](media/gallery-zh.png)

## Windows 1.0.0 预览版

**无签名预览版**。Windows 可能显示未知发布者或阻止运行。请从 `sheeepa/Shijing` 的 Releases 页面核对版本与 SHA-256。校验值只能比对文件内容，无法证明发布者身份。保持系统防护开启，来源存疑或系统阻止时请停止。

安装、升级、修复及卸载未在干净 Windows 系统实测。建议先用便携版和独立测试库，保留原件与资料库备份。

[发行页与校验表](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1) · [当前用户安装版](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingSetup.exe) · [完整便携版](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingPortable.zip)

使用 Windows 11 x64。桌面包自带 .NET 运行时。基础功能无需账号、系统 Python、模型、UE 或 Blender。其他 Windows 版本及硬件组合的验证范围见 [兼容性](guide/Compatibility.md)。

1. 核对下载渠道和 SHA-256。把便携包完整解压到新的可写目录，打开 `App\Shijing.Avalonia.exe`。
2. 创建空资料库。用「链接目录」浏览原位置，或用「收集文件」保存独立副本。
3. 按 Ctrl+F 输入名称的一部分。打开详情，检查格式、尺寸和缺件，再加入选材篮。用「导出文件」取回选中的原件。

## 查看、选材、交付

| 想做什么 | 在拾景里 |
| --- | --- |
| 确认一件资产是否合用 | 查看原名、展示名和已确认标签。筛选材质主色、格式或实测尺寸。未知值单列。 |
| 找出缺失贴图 | 查看材质与依赖关系，核对缺件和当前可见的使用者。 |
| 比较几项候选 | 多选、对比、收藏，或在选材篮里合并本次需要的物件。 |
| 把文件带走 | 核对原件与关联文件再导出。搬库时另建迁移包，检查包含的原件和依赖。 |

![GLB 座椅的静态模型查看器，显示材质槽、三角面与尺寸](media/model-zh.png)

*静态 GLB 在拾景中实际渲染。预览采用简化光照，请在目标宿主复核最终材质。*

![六件候选素材组成的选材篮](media/basket-zh.png)

*图库里的方形图片是专为演示制作的渲染图，与三维模型文件分别记录。*

## 按需启用

**本机智能搜索**需要另行取得兼容的离线检索组件和使用授权。文字、参考图及图文查询都受资料库范围约束。相似项会折叠，可能出现误收和漏检。深度复核仅在明确请求后运行。[组件和模型条款](guide/Notices/Consent.md)

**AI 客户端访问**默认关闭。通过本机 MCP 配对后，按客户端、资料库、资产包和操作授权。路径和原件内容必须分别批准。外部客户端可能把内容发往其他服务。[配置、撤权与停用](guide/MCP.md)

**工程交付**可先导出文件并手动导入。宿主适配器独立获取，桌面包不含编辑器或插件。使用前请核对宿主版本和许可，并先在独立测试工程中验证。

[使用指南](guide/Guide.zh.md) · [安装与校验](guide/Acceptance.md) · [恢复与回退](guide/Recovery.md) · [更新记录](guide/Changes.md) · [报告问题](CONTRIBUTING.md) · [安全联系](SECURITY.md)

## 开源与构建

[完整源码 ZIP（桌面、UE、Blender）](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/Shijing-1.0.0-Source.zip) · [从源码构建](BUILD.md) · [代码布局与依赖](DEPENDENCIES.md) · [核验程序](verify_preview.py)

桌面应用、MCP、读取器和本机推理适配器以 [Apache-2.0](LICENSE) 提供。自行编译时使用通用图标和独立安装标识。官方名称、标志与展示图片适用[品牌说明](guide/Notices/Brand.md)。

[Blender 插件源码](integrations/Blender/shijing_bridge/__init__.py) · [安装 ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBlender.zip) · [安装与使用](guide/Blender.md) · [GPL-3.0-or-later](integrations/Blender/shijing_bridge/COPYING)

桌面、UE 和 Blender 的源码都在本仓库。安装 Blender 插件时只需下载 `ShijingBlender.zip`。保留原 Apache 贡献声明。

[UE 5.9 插件源码](integrations/UnrealEngine/ShijingBridge/README.md) · [独立源码 ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBridge-UE5.9-Source.zip) · [构建与使用](guide/UE.md)

在 UE 内容浏览器中定位静态网格、核对依赖、复用和回库。自研插件代码使用 Apache-2.0。需要自行取得 UE 5.9.0 和 C++ 工具链。桌面程序可以独立使用。

## 许可

请阅读[使用与转发说明](TERMS.md)及随包的 `Notices`。自有代码、第三方程序、品牌和可选模型各有适用条款。公开资料以本页和各次发行附件列出的实际内容为准。
