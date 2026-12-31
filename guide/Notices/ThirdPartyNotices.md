# 拾景 · 第三方软件与来源

拾景自有代码按 Apache License 2.0 提供。原始声明与许可全文见 Notices/NOTICE 和 Notices/LICENSE。品牌、图标及官方标志的使用说明见 Notices/Brand.md。上游库、用户选择的模型和美术资产各自适用其原有条款。

## Windows x64 主程序

- 桌面使用 Avalonia 12.2.2、CommunityToolkit.Mvvm 8.4.2 和 .NET 10.0.16。界面、图形、字体整形及相关运行文件的声明见 Notices/Desktop、Notices/MVVM 和 Notices/DotNet。
- 数据存储使用 Microsoft.Data.Sqlite 10.0.16、SQLitePCLRaw 2.1.14 及其 Windows 原生 SQLite 库。SQLite 引擎与托管绑定分别列明。
- 通过独立进程中的 Prowl.Clay 和 Prowl.Vector 4.0.0 核实受支持的静态 OBJ 和 FBX。仅使用当前授权的模型和配套文件。
- 静态 glTF 读取使用 SharpGLTF 1.0.7 与 StbImageSharp 2.30.16。材质视口使用 Aura3D 0.0.5 和 Silk.NET 2.22.0。通过材质接口在受核对的环境光阶段接入已绑定的遮蔽通道，未修改上游程序集。版本、作者和许可见 Notices/Desktop。
- ZIP 和 PNG 的 CRC-32 使用 System.IO.Hashing 10.0.8。图片读取使用 SkiaSharp 3.119.4、Hjg.Pngcs 1.1.5、StbImageSharp 2.30.16 与 TinyEXR.NET 1.3.0。原始声明及附加许可见 Notices/Desktop。
- 本机 MCP 使用官方 ModelContextProtocol.Core 2.5.0 和 Microsoft 扩展库。许可及附属声明见 Notices/MCP。
- 独立的 .NET 读取器负责解析已授权输入，桌面核对读取器及依赖摘要。UE 包仅在受限范围内提取索引、注册表和缩略图，不加载引擎对象。

请在 Notices/Sources.md 查阅来源及版本索引。桌面依赖清单按成品中实际存在的程序库核对。包含某一平台的托管接口不代表该平台已经通过运行验收。

## 独立组件与使用范围

自备的模型、Python 推理组件、宿主插件和美术资产适用各自的许可。两个桌面包都不含这些组件。内嵌的本机适配脚本只在组件获准后运行。参见 Notices/Consent.md。请勿从已安装的组件中提取模型或第三方运行库进行再分发。

本机安装器使用 WiX 4.0.6 标准安装引擎。请随同分发 Notices/WiX/MS-RL.txt。Microsoft .NET 运行文件及其附属组件分别受原发布者条款约束。使用或转发前请核对 Notices/DotNet/LICENSE.txt、ThirdPartyNotices.txt 和对应的 Microsoft 许可。应用图标按 Notices/Brand.md 单独管理。系统字体由 Windows 提供。

# SceneTrove · Third-party software and sources

SceneTrove’s original code is provided under Apache License 2.0. See Notices/NOTICE and Notices/LICENSE. The brand and official artwork are addressed separately in Notices/Brand.md. Third-party software, user-selected models and artwork retain their own terms.

## Windows x64 application

- The desktop uses Avalonia 12.2.2, CommunityToolkit.Mvvm 8.4.2 and .NET 10.0.16. See Notices/Desktop, Notices/MVVM and Notices/DotNet for UI, graphics, text shaping and runtime terms.
- Local storage uses Microsoft.Data.Sqlite 10.0.16 and SQLitePCLRaw 2.1.14 with its native Windows SQLite library. The engine and managed bindings are identified separately.
- Prowl.Clay and Prowl.Vector 4.0.0 handle supported static OBJ and FBX scenes in an isolated reader. Access is limited to the authorized model and its companions.
- The isolated static glTF reader uses SharpGLTF 1.0.7 and StbImageSharp 2.30.16. The viewport uses Aura3D 0.0.5 and Silk.NET 2.22.0. A material override samples the bound occlusion map in the verified ambient pass. Upstream assemblies are unchanged. See Notices/Desktop for authors, versions and terms.
- System.IO.Hashing 10.0.8 checks ZIP and PNG CRC-32 values. Image reading uses SkiaSharp 3.119.4, Hjg.Pngcs 1.1.5, StbImageSharp 2.30.16 and TinyEXR.NET 1.3.0. See Notices/Desktop for attribution and third-party notices.
- The local MCP server uses the official ModelContextProtocol.Core 2.5.0 and Microsoft extension libraries. See Notices/MCP for terms and additional notices.
- The desktop verifies the .NET media reader and its dependencies. Offline UE inspection reads bounded metadata and thumbnails without loading engine objects.

Consult Notices/Sources.md for the source and version index. The desktop inventory is checked against files actually present in the application. A managed platform interface does not establish verified support for that platform.

## Separate components and rights

User-supplied models, Python inference environments, host add-ons and artwork have separate licenses. Neither desktop package includes them. The embedded local adapter runs only with an approved component. See Notices/Consent.md. Do not assume redistribution rights for separately acquired models or runtimes.

The installer uses the WiX 4.0.6 standard bootstrapper. Preserve Notices/WiX/MS-RL.txt. Microsoft .NET runtime files and associated third-party components have their own terms. Review Notices/DotNet/LICENSE.txt, ThirdPartyNotices.txt and applicable Microsoft terms before use or redistribution. The icon is covered separately by Notices/Brand.md. Windows supplies system fonts.
