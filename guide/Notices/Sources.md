# 组件来源 / Component sources

这是 Windows x64 程序的版本与许可索引。桌面包不含模型权重、AI 运行包、UE 引擎或美术资产。离线组件由用户单独选择。请保留本目录中的许可全文和附属声明。

The application includes the Windows x64 components listed below. Models, AI runtime packages, Unreal Engine and art assets are separate. Use the notices supplied with any additional component.

## Desktop

- [Original software](NOTICE) · [Apache License 2.0](LICENSE) · [Brand and artwork](Brand.md)
- [Windows assemblies, native files, versions, authors and hashes](Desktop/Components.txt) · [MIT terms and attributions](Desktop/MIT.txt)
- [.NET runtime 10.0.16](https://github.com/dotnet/runtime/tree/v10.0.16) · [Runtime terms](DotNet/LICENSE.txt) · [Third-party notices](DotNet/ThirdPartyNotices.txt)
- [Avalonia](https://www.nuget.org/packages/Avalonia/12.2.2) · [CommunityToolkit.Mvvm](MVVM/License.md) · [ModelContextProtocol.Core](MCP/License.txt)
- [Microsoft.Data.Sqlite](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.16) · [SQLitePCLRaw](https://www.nuget.org/packages/SQLitePCLRaw.lib.e_sqlite3/2.1.14)
- [SQLite 3.54.0 source ID](https://sqlite.org/src/info/be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3) · [SQLite copyright information](https://www.sqlite.org/copyright.html). This version is identified in the Windows e_sqlite3.dll. The managed bindings have their own licenses.

## Windows 安装包 / Windows installer

SceneTroveSetup.exe 使用 WiX Toolset 4.0.6 的 Burn 和标准安装界面。WiX Toolset Team，Copyright (c) .NET Foundation and contributors. All rights reserved. [Microsoft Reciprocal License](https://licenses.nuget.org/MS-RL) · [WiX source revision](https://github.com/wixtoolset/wix/tree/73c897383236ddbbbc6ba257634013c1269ceec2)。
The packaging tools come from the official NuGet feed. The portable application requires neither the WiX command-line tools nor a machine-wide .NET installation.

请保留 [WiX 许可全文](WiX/MS-RL.txt) 与 [对应版本源码](https://github.com/wixtoolset/wix/tree/73c897383236ddbbbc6ba257634013c1269ceec2)。安装包使用未修改的标准安装引擎。

Keep the [WiX license](WiX/MS-RL.txt) and the upstream source reference. The installer uses the unmodified standard bootstrapper.

## 可选组件 / Optional components

[离线模型说明 / Offline models](Consent.md) · [隐私 / Privacy](Privacy.md). No model, Python environment, engine, host add-on, or editor binaries are included.
