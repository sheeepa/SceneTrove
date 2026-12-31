# Windows 兼容范围 · Compatibility

**集成预览**　模块、命令、归档和回执标识已更新。既有宿主实测记录来自更名前的版本。新插件仅完成源码和桌面协议核对，尚未在宿主内复验。请使用配套版本和独立测试工程。

**Integration preview**  Module, command, archive and receipt identifiers changed. Host results refer to earlier builds. This revision has source and desktop protocol checks only. Use the matching plug-in in a separate test project.

版本见同目录 VERSION。请用外部 ReleaseManifest.json 核实来源、签名状态与共同载荷。下表区分桌面验收和独立插件已核实的历史范围。插件实测来自更名前的历史版本，不能推及所有宿主版本或当前组合。

The adjacent VERSION file identifies the build. ReleaseManifest.json identifies the source, components and package checks. Host observations describe earlier isolated runs before the technical rename. They do not certify a new desktop and host combination.

| 环境或操作 · Environment | 实测与限制 · Evidence and limits |
|---|---|
| Windows x64 | Windows 11 x64 单机，其他系统未确认。Tested on one Windows 11 x64 system. No hardware minimum or Windows 10 certification. |
| 显示 · Display | 真实 Windows 窗口与离屏中英文控件，受控文字和缩略图缩放。Physical monitor changes, system IME interaction and manual input remain unverified. |
| 基础环境 · Runtime | 内置 .NET 10 x64。名称查找、基本检查与原件取回不要求启用推理。No weights bundled. No clean-machine certification or system-wide network disconnection test. |
| 安装与便携 · Packages | 相同应用载荷，实际拆包比对与隔离启动。安装行为和卸载归属按规则与模拟检查。Refer to the release manifest for actual signature and installation checks. Extracted startup alone cannot establish installation, shortcut or uninstall behavior. |
| 本机存储 · Storage | 本机固定盘独立目录、小型授权副本、受控断盘和恢复。保留完整程序、解包目录、旧库备份和所选原件的空间。Allow for an extra copy while updating. NAS, removable storage and capacity limits require separate qualification. |
| 图片 · Images | PNG、JPEG、TGA、Radiance HDR、单部件扫描线 EXR 的定向样本。通道、透明背景及缺色源分别处理。No universal codec or HDR support. |
| 三维 · Models | 静态 glTF、GLB、OBJ、FBX 的小样本，视角与材质受读取范围限制。缺件与不支持的材质保留提示。No animation, rig or complete material-system certification. |
| 本机推理 · Local AI | 已登记的可选 Python CPU 图文编码组件，四件样本。量化识图、GPU 建库、模型训练和全库盲测均未纳入。Similarity can return a different subject. Name search remains available. |
| Blender | 5.2.3 LTS，独立后台进程、工厂设置，静态单网格 GLB、内嵌 PNG、独立 PNG。导入、保存、隐藏归档后重开、复用、回库及受保护撤回。Background data-block verification only. No interactive or cross-version certification. |
| Unreal Engine | 5.9.0 CL 61469031，独立项目插件与无渲染测试，单槽静态 FBX 和一张 PNG。核实归档、复用、重开、内容浏览器选中、三包迁移、托管回库和闭合测试目标撤回。Headless editor control, no physical drag, viewport fidelity, arbitrary dependency graph or cross-version claim. |
| UE 原生迁移 / Packages | 同一 5.9.0 构建。两组 StaticMesh、Material、Texture2D，共六件独立 .uasset。实测按需、整组、同名异目录、重开、复用、选中回库与依赖恢复。Only the tested build and standalone /Game packages. Maps, soft references, scripts, external mounts, separate bulk files and other builds are unverified. |
| 定向发送 / Connected send | 本机目录与锁，UE 和 Blender 各自实测接收、断线与重开。UE 内容根目录的拖放事件由程序构造。No physical mouse input, remote pairing or unattended project edits. |
| 编辑器并行 / Editor coexistence | 一份 UE 已打开时，经明确确认的单线程 CPU 普通查找。预查、撤销和拒绝分别验证。One controlled request, no performance claim or batch work. |
| MCP | 本机受控 stdio 客户端，授权范围、越权、撤权、重试与停用。外部 AI 产品需单独验证。No automatic pairing or remote access. |

## 已知问题 / Known issues

相似结果可能误收其他主体，缺少目标时也可能返回相似物。个别描述会漏检。先核实可见范围、模型版本和明确筛选，再按原名复核。深搜需要主动选择。旧代次与新代次不兼容时请按库重建。来源离线时无法取回原件。

Suggestions may show the wrong subject, even when the target is absent. Some descriptions may also return no match. Check scope and filters, search by name and inspect the original. Deep review needs an explicit request. Rebuild incompatible generations separately. Reconnect offline sources before exporting originals.

## 使用前核对 · Before use

程序不主动更换已安装的宿主插件。首次体验请选独立试用库和新目录。大型文件、复杂依赖或长路径可能超出读取与交付预算。模型、资料库和工作副本空间另计。详情见 Recovery.md。

Use a separate evaluation library. Existing host installations are left alone. Large files, long paths and complex dependency graphs can exceed reader or delivery limits. Account for model files, libraries and copies separately. See Recovery.md.


宿主实测沿用上版隔离记录。本版更新了插件显示文本和版本信息，未重新启动宿主。
Host results cover the preceding isolated runs. The renamed plug-ins have display and metadata changes and were not rerun in an editor.
