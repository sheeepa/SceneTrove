[← 拾景主页](../../README.md) · [更新日志](../../CHANGELOG.md) · [English](EN.md)

# 拾景开发路线图

这里按美术工作流程列出已经可以使用的功能和后续方向。发布内容以[发行记录](https://github.com/sheeepa/Shijing/releases)为准，后续方向没有承诺日期。

## 已发布 · 1.0.0-beta.15

| 工作阶段 | 当前可用 |
| --- | --- |
| 整理 | 总目录自动分包、封面与统计、变化检查、暂停和人工纠正 |
| 浏览 | UE 与 glTF、GLB、OBJ、部分 FBX 静态模型，以及五类常用图片 |
| 查找 | 名称与路径、中英文智能搜索、参考图、按包筛选 |
| 选材 | 主选与备选、来源许可、版本关联和相似建议 |
| 制作 | 规格体检、通道打包、法线方向处理、命名副本与批次恢复 |
| 扩展 | 自定义只读测量检查包，附 C# 示例 |
| UE | 依赖与冲突只读预查、材质和实例命名建议 |

[支持的格式和限制](FEATURES.md) · [制作台教程](WORKSHOP.md) · [只读检查包](../../examples/checks/Guide.md)

## 后续方向

- **更容易找到合用的物件。** 改善跨包和双语结果，减少部件误匹配，帮助理解排除条件和空结果。
- **覆盖更多美术资料。** 扩大交换格式与复杂材质的兼容范围，让无法读取的内容更容易定位。
- **更便于团队复用。** 逐步丰富检查模板、项目规范和开发者示例。
- **更好地衔接 UE。** 改善制作前的依赖、材质和命名核对。当前版本不会修改引擎工程。

欢迎[提出需求](https://github.com/sheeepa/Shijing/issues/new?template=04-feature.yml)。请说明手上的文件类型、原来的操作和最费时间的一步，不需要上传实际素材。

## English

**Available in beta.15** — Automatic pack discovery and management, a multi-format gallery, bilingual search, reference images, scene plans, provenance, version links, local copy processing and declarative checks. UE preflight is read-only.

**Directions** — Better search across packs and languages, broader file support, reusable project checks and improved UE preparation. These are possible directions without a promised date. See [release notes](../../CHANGELOG.md) for shipped features.
