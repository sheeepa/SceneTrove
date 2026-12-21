# 从源码构建 / Build from source

这是 1.0.0-beta.15 原生 Windows 应用的独立源码快照。包含 Rust 核心及 SQLite 迁移、C# / WPF 客户端、离线推理适配器、组件清单和安装引导程序源文件。官方 Logo 和图标不在开源范围，桌面模板使用通用网格图形。官方安装器和便携包沿用官方标志。

## Windows x64

准备 PowerShell 7、Rust stable（支持 Rust 2024，含 x86_64-pc-windows-msvc）、Visual Studio 的 MSVC C++ 工具链和 Windows SDK、.NET 10 SDK 与 Windows Desktop Runtime。首次还原依赖需访问 crates.io 与 NuGet。进入源码根目录执行以下命令。

```powershell
./build.ps1
./build/app/Shijing.Wpf.exe
```

脚本构建 light-edition 核心，将其 SHA-256 和公开组件地址绑定到桌面程序。开发构建依赖本机 .NET 桌面运行环境。构建脚本不安装系统依赖、不下载模型、不创建资产库。首次运行建议新建独立资料库。打包的官方发行版自带 .NET。

- native/apps/core 负责装配与本机协议，native/crates 包含领域、用例、SQLite、平台、HTTP 与模型适配。
- desktop/Contracts、Client、Presentation 和 Wpf 分别定义接口、访问服务、处理界面逻辑与实现窗口。
- tools 中的 Python 文件在编译时嵌入核心，实际模型环境按需安装。release/PublicComponents.json 记录组件内部清单身份。DirectPins.cs 和 PackBlocks.cs 是文件及分块摘要，不含权重。
- release/NativeSetup.cs 是官方 Windows 引导程序源码。安装器使用构建时生成的 Sealed 常量（便携 ZIP 和清单的 SHA-256）及名为 image 的 ZIP 资源。日常源码构建直接运行桌面程序。
- 该快照不包含内部开发历史、私人素材、发布凭据、测试作业、旧网页应用或独立的 Unreal Editor Bridge。公开版只做静态工程预查。

## English

Use Windows x64 with PowerShell 7, stable Rust with the MSVC target and Rust 2024 support, the MSVC C++ toolchain, Windows SDK, .NET 10 SDK and Windows Desktop Runtime. Run the two commands above from this directory. Initial dependency restore needs crates.io and NuGet. Start with an independent library.

This builds the desktop app and core, with a generic source-build glyph. The official installer uses separately reserved artwork and a private .NET runtime. Weights, private release infrastructure, engine tools and user assets are excluded. See [dependencies and sources](DEPENDENCIES.md) and [brand rights](TRADEMARKS.md).


[独立数值检查示例](examples/checks/Guide.md) · [Check package example](examples/checks/Guide.en.md)
