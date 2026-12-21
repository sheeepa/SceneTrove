# 拾景 · 只读检查包开发指南

本机预览 · Windows x64 · 协议 1.0 · [English](Guide.en.md)

## 先试一次

1. 打开拾景，导入一个有尺寸的静态模型。进入详情的「原件与技术信息 → 只读扩展」。也可从「管理来源与备份 → 管理只读扩展」先安装。
2. 选择 Height.sjcheck。核对发布者、规则和 SHA-256，与提供者单独给出的清单对照。发布者名只是自报信息。确认安装，再点击启用。
3. 用「检查当前物件」查看高度、面数、像素宽度。高度大于 1000 毫米会提示超限，未填单位的 OBJ 会提示缺少读数。没有像素宽度的模型显示不适用。
4. 关闭窗口或点取消可丢弃待返回结果。停用保留设置。卸载移除本地规则，原包、资产和历史记录不受影响。已经选择此件的场景不会自动换件。

## 创建新包

只在开发机需要 PowerShell 7 与 .NET 10 SDK。将 HeightCheck.cs 与 Make.ps1 放在一起，从一个普通的开发目录打开 PowerShell。输出目录必须是新目录，不能位于资产空间、生产库或 UE 工程。构建从已装 SDK 的目标包离线还原，不下载项目依赖。

```powershell
./Make.ps1 -OutputFolder ./Example1 -HeightMm 1000 -Version 1
dotnet ./Example1/Build/bin/Release/net10.0/HeightCheck.dll simulate ./Example1/Height.sjcheck 1250
./Make.ps1 -OutputFolder ./Example2 -HeightMm 1500 -Version 2
```

第一次模拟应显示 heightMm high。将第二份包安装到同一资料库，确认升级、再次启用，1250 毫米会通过。开发自己的检查时修改 C# 中的 id、publisher 与 checks，然后用新目录重新生成。若希望保留旧默认，先保留旧文件；需要降回旧规则时停用、卸载新版，再核对并安装旧包。不要把构建目录当作检查包。普通用户只需要 .sjcheck 文件。

## 文件约定

UTF-8 无 BOM，单文件最多 32 KiB。清单用 JSON。全部字段见 HeightCheck.cs，未知结构字段拒绝。id 和 publisher 为 3 至 52 个小写 ASCII 字母、数字、点与短横线，首字符为字母，最后不能为点，不允许连续点。版本为递增正整数。主版本必须是 1，次版本取双方较小值。minHost 与 maxHost 包含 1。平台固定 windows-x64，入口固定 builtin:validate-v1。能力取交集，只实现 validate。权限只能有 measurements，依赖为空。包不能指定可执行文件。

recipe 是最多 4096 字节的 JSON 字符串。sha256 是对该字符串解析出的原始 UTF-8 内容计算的小写摘要。示例编译器已完成此步骤。每份包最多七条规则，各选一个不同字段。min 与 max 为闭区间非负整数，不超过 2147483647。required 控制缺读数时提示未知或跳过。不能根据几何单位未知的原始数值判定物理高度。

| 字段 | 内容 |
| --- | --- |
| widthMm、depthMm、heightMm | X、Y、Z 毫米 |
| triangles、slots | 三角形和材质槽数量 |
| widthPx、heightPx | 图像像素尺寸 |

## 运行与失败

程序只运行自身的受信检查器。检查包提供声明数据。禁止脚本、动态库、任意程序和依赖下载。独立进程每次只接收所选测量值，其他字段为空。标准输入与输出各两帧，前四个字节是小端长度，之后是 UTF-8 JSON。每帧最多 16 KiB，每次检查最多 3 秒，单进程提交内存限 96 MiB。第一轮 hello 和 ready 协商，第二轮 validate 返回有序状态。请求号、匿名输入令牌、范围、目录、修订、代次、截止预算必须一致。桌面、资产文件与 Bridge 凭据不进入帧。

ok 为符合，low 和 high 为越界，unknown 为缺少必需读数，skip 为不适用。InvalidInput 检查清单和字段。CapabilityDenied 检查版本、权限及启用状态。Blocked 核对摘要与升级顺序。RevisionConflict 或 ScopeChanged 应重新打开当前物件。ProviderUnavailable 请刷新，连续三次工作进程失败后规则自动停用。先解决原因，再主动启用。该边界不足以运行来历不明的原生代码。
