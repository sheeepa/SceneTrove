# 从源码独立构建

先解压完整源码包 `SceneTrove-1.1.0-beta.1-Source.zip`，在包含 `build.py` 的源码根目录中执行。离线文档包不含程序源码。

可以在空目录中构建，不需要既有的拾景程序、模型、账号、编辑器插件或 Git 历史。建议先用短的本机路径。构建只产生文件，安装须另行决定。

## Windows 11 x64

使用 PowerShell 7 x64。下列版本对应此快照的锁定输入。

| 工具 | 使用条件 |
| --- | --- |
| .NET SDK 10.0.405 x64 | dotnet 所在目录应含 Microsoft.NETCore.App 10.0.16 及其 hostfxr。构建会比对运行文件摘要。 |
| Python 3.11 或更新版本 | 构建器使用标准库。运行基础桌面功能不要求系统 Python。 |
| WiX 与 Bal 扩展 4.0.6 | 仅在另建安装器时需要两个原始 NuGet 包。版本与摘要见 `packaging/windows-tools.json`。 |

在仓库根目录执行。输出目录必须尚不存在。默认构建可以访问 NuGet 官方源，已有完全缓存时可选离线模式。

```powershell
python -B build.py --out ..\scenetrove-build --test
```

第一次构建后打开 `..\scenetrove-build\Portable\App\SceneTrove.Avalonia.exe`。完整便携包为 `..\scenetrove-build\CommunityPortable.zip`。不要把资料库或个人文件放入构建目录。试运行使用新库。

如已有锁定的工具链及本机 NuGet 目录，可用以下命令离线构建，并同时生成社区安装器。示例目录需替换为自己的实际目录。WiX 文件夹须含 `wix.4.0.6.nupkg` 和 `wixtoolset.bal.wixext.4.0.6.nupkg`。不需要时省略 `--wix`。

```powershell
python -B build.py --out ..\scenetrove-offline --offline --feed ..\nuget --wix ..\wix --test
```

- `--test` 会用合成输入验证隔离的 C# 读取器、对构建出的业务程序集执行 C# 检查，再启动桌面自检。桌面自检需要可用的 Windows 图形会话，使用临时空资料库。不会安装应用或加载真实工程。
- 支持独立修改、重新编译与本机运行。打开 `desktop/Avalonia` 单个工程无法替代完整构建。入口绑定隔离读取器及其依赖的整组摘要，改动后请在新的输出目录重新执行构建。
- 社区版标注为 `1.1.0-beta.1-community`，使用独立的通用图标、安装身份与设置位置。对外提供衍生版本时请更换品牌。两种构建的资源、生成元数据和文件摘要会有差异。
- `tools/native_encoder.py` 由桌面适配器嵌入。模型及其运行环境不参与编译，未配置时保留名称与属性查找。请阅读[组件条件](components.md)。
- 无法复现时先核对 SDK、目标平台、依赖锁、文件完整性与剩余空间。不要关闭检查或覆盖旧输出。第三方条款和源码布局见 `DEPENDENCIES.md`。

## 验收构建结果

核对构建命令退出成功、测试通过及输出 ZIP 的摘要。在新目录中完整解压，自建测试库并按[快速入门](quick.md)核对。社区构建与官方资源不同，请勿将其标为官方安装包。
