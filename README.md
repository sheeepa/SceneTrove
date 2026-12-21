# 拾景 Shijing

在自己的 Unreal Engine 素材目录里，用一句话或一张参考图找到场景物件。对比候选、保存选材方案，并预查项目依赖。Windows x64 桌面应用，支持中文与英文。

## [下载 Windows 安装版 · 约 78 MB](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-Setup.exe)

[便携 ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-win-x64.zip)　·　[使用指南](docs/native/LIGHT_GUIDE.md)　·　[所有发行文件与校验值](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.14)　·　[English](#english)

> **1.0.0-beta.14 公开测试版，未签名。** Windows 可能显示未知发布者提示。请核对下载来源与 [SHA-256](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/SHA256SUMS.txt)，遵守设备安全策略。首发未完成独立干净电脑与实际公网全程验收。建议先用新库和少量有权使用的资产。

### 第一次使用

1. 运行安装器。便携版请先完整解压，然后打开 `Try/Shijing.Wpf.exe`。下载源码的 ZIP 用于开发，无需为正常使用安装开发工具。
2. 新建资料库。只想浏览和按名称查找，可以先跳过智能组件。旧版升级前请备份，使用安装器复制已关闭的旧库。[升级与回退](docs/native/LIGHT_CHANGES.md)
3. 想用中英文或图片检索，阅读条款并确认启用智能搜索。选择资产目录，确认仅链接。原始文件保持原位。后台任务可暂停，已完成的批次可以先搜。

| 按需组件 | 首次下载 | 用途 |
|---|---:|---|
| 智能搜索 · 推荐 | 约 1.87 GB | EmbeddingGemma 2 分别索引文字与预览。日常 CPU 查询支持中英文、混输和参考图 |
| 补充图片说明 · 可选 | 约 1.95 GB | Qwen3-VL 2B 在本机为预览生成说明，耗时更长，结果可能有误 |

程序按需从 GitHub Releases 获取运行文件，从 PyPI 获取 Intel OpenMP，从魔搭或 Hugging Face 获取权重。下载中断可继续。安装后可以离线使用。请为建库另留 80 GiB 可用空间。独显扩展未包含在此版附件中。

**检索范围**　先按目录、类型和明确筛选限定范围，再比较文字与图片。快速模式综合两路证据，深度模式尝试复核靠前结果的主体。证据不足时可以没有结果。复杂否定、部件与整件、缺图物件可能误判，重要条件请显式筛选并核对原件。UE 工程只读预查，不写入工程。

**隐私与反馈**　下载站点可见文件请求。资产、参考图与搜索词留在本机。[隐私说明](docs/native/LIGHT_PRIVACY.md) · [报告问题](https://github.com/sheeepa/Shijing/issues)。请勿上传私有资产、项目路径、令牌、资料库或未脱敏的日志。

## English

[Download Windows x64 Setup](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-Setup.exe) · [Portable ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Shijing-win-x64.zip) · [English guide](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Guide-en.html)

Browse local Unreal Engine assets, compare picks, save scene plans and review dependencies. Create a new library and link a folder. Back up before upgrading and copy a closed library through Setup. Browsing by name works without AI.

Smart Search downloads about 1.87 GB after consent. It supports English, Chinese and image queries on CPU. Optional local captions add about 1.95 GB. Runtime files come from GitHub and PyPI. Model weights come from ModelScope or Hugging Face. Allow 80 GiB free for indexing. Assets and queries stay on your machine. UE preflight is read-only.

This unsigned public beta has not completed independent clean-machine or end-to-end public network acceptance. Check the official release and file hashes. Matches and generated descriptions may be inaccurate.

## 开发与授权 / Development and licensing

[从源码构建 / Build](BUILD.md) · [Apache License 2.0](LICENSE) · [NOTICE](NOTICE) · [品牌与 Logo / Brand rights](TRADEMARKS.md) · [第三方许可和源码 / Dependencies](DEPENDENCIES.md)

拾景自研代码采用 Apache-2.0。官方名称、Logo 和图标的相关权利由权利人保留。源码使用通用图形。完整第三方原文与受 MPL 覆盖的对应源码见 [Third-Party-Notices.zip](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Third-Party-Notices.zip)。

Original code is available under Apache-2.0. Official branding is separately reserved. The source uses a generic glyph. Third-party components retain their respective terms.
