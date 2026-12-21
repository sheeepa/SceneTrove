[← 拾景 Shijing](README.md) · [开发路线图 / Roadmap](docs/guide/ROADMAP.md) · [全部发行版 / Releases](https://github.com/sheeepa/Shijing/releases)

# 更新日志 / Changelog

这里记录公开版本与用户可见的文档变化。未来计划见路线图。每个版本的下载文件与校验值以对应的 GitHub Release 为准。

## [1.0.0-beta.15](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.15) · 2026-12-22

- 一次链接父目录，自动分包、生成封面、检查新增和变更。支持手动纠正、拆合、暂停和恢复。
- 在同一图库里查找静态 glTF、GLB、OBJ、部分 FBX、常用图片和 UE 物件。加入来源许可、关系与版本管理和重复建议。
- 制作台提供规格检查、通道打包、法线方向转换、命名副本与批次恢复。只读扩展提供可自定义的测量检查。UE 工程仍为只读预查。
- [推荐安装版](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.15/Shijing-Setup.exe)约 79 MB。请备份旧库并为新版新建资料库。未签名，格式有[范围限制](docs/guide/FEATURES.md)。

Beta.15 adds automatic pack discovery, static mesh and image formats, version links, permission records, local copy workflows and read-only checks. Create a separate library and keep your previous app and library. [English guide](docs/guide/EN.md).

## 文档与社区 / Documentation and community

以下改动仅涉及项目页面和协作方式，已安装 beta.14 的用户无需重新下载。

- [Poly Haven 展示与图文指南](https://github.com/sheeepa/Shijing/commit/687457bda0733b246bb38edf8c72b04823cb921a)上线，新增安装、选材案例、英文入口和素材来源说明。
- 更新[路线图](docs/guide/ROADMAP.md)，区分已发布、下一步和长期探索。
- 增加[贡献指南](CONTRIBUTING.md)、[分类反馈表](https://github.com/sheeepa/Shijing/issues/new/choose)、提交检查单和[私密安全报告入口](SECURITY.md)。

These updates cover the gallery, guides, roadmap and feedback channels. The beta.14 binaries are unchanged.

## [1.0.0-beta.14](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.14) · 2026-12-21

**首次 GitHub 公开预发行 / First public prerelease**　Windows x64

### 可以做什么

- 安装或完整解压便携版，切换中英文界面，链接本机 UE 资产目录。
- 浏览预览、按名称和路径查找。启用智能搜索后可使用中英文、混合描述或参考图，完成索引的批次可以先搜。
- 可选本机图片说明。日常查询使用 CPU。首次使用组件需确认下载或复用本机文件。
- 挑选、比较、保存场景方案，并对已有 UE 工程执行只读依赖预查。

### 下载和升级

[Windows 安装版](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-Setup.exe) · [便携版](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-win-x64.zip) · [SHA-256](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/SHA256SUMS.txt) · [首发源码](https://github.com/sheeepa/Shijing/tree/v1.0.0-beta.14)

本体约 78 MB。智能搜索首次另需约 1.87 GB，选装图片说明另需约 1.95 GB。建索引请额外预留 80 GiB。升级前请备份，保留旧库和旧程序。[升级与回退](docs/native/LIGHT_CHANGES.md)

### 已知限制

- 未签名的公开测试版。独立电脑和公网全流程验收尚未完成。
- 复杂排除、缺图和部件识别仍可能出错。预查不能保证 UE 加载成功，程序不会写入已有工程。
- 示例图库不随包提供。公开版不直接读取 glTF、FBX 或 OBJ 模型。

### English

The first public Windows build offers a setup program and portable ZIP, local UE asset browsing, optional offline text and image search, comparisons, saved plans and read-only dependency checks. It is unsigned. Clean-machine and end-to-end public download testing remain incomplete. Back up your library before upgrading. [English guide](docs/guide/EN.md)
