[← 拾景 Shijing](README.md) · [路线图](docs/guide/ROADMAP.md) · [English](#english)

# 参与拾景

美术用户可以分享一个具体的使用场景，译者可以指出哪个按钮的用词难懂，开发者可以提交小范围修复。前两种参与方式不需要安装开发工具。

## 先选一个入口

| 你遇到的事情 | 从这里开始 |
| --- | --- |
| 安装、解压或智能组件下载卡住 | [安装与下载](https://github.com/sheeepa/Shijing/issues/new?template=01-install.yml) |
| 闪退、按钮失效、资料显示异常 | [程序问题](https://github.com/sheeepa/Shijing/issues/new?template=02-bug.yml) |
| 结果跑偏、排除失效、漏掉已知物件 | [搜索质量](https://github.com/sheeepa/Shijing/issues/new?template=03-search.yml) |
| 想支持新格式或省去重复操作 | [功能建议](https://github.com/sheeepa/Shijing/issues/new?template=04-feature.yml) |
| 有使用疑问、文档错误或翻译建议 | [使用与文档](https://github.com/sheeepa/Shijing/issues/new?template=05-help.yml) |
| 可能泄露隐私或造成越权访问 | [私密安全报告](SECURITY.md) |

先查[常见问题](docs/guide/FAQ.md)和[已有讨论](https://github.com/sheeepa/Shijing/issues)，同一个问题可以补充版本和复现条件。每个新 Issue 聚焦一件事。可以用中文或英文。

## 怎样写出有用的反馈

> 我在 Windows 11 上使用 beta.14 便携版。选择全部物件，等索引完成，用快速模式搜索「完整木门」。我知道库里有一扇完整木门，但前五件都是把手。切换到名称查找能找到它。

这种描述已经能帮助定位问题。无需发送原始素材。若问题与真实项目相关，可用虚构名称和可公开的小样本说明。怀疑资料受损时先停止写入并保留本机备份，避免在唯一副本上重复操作。

**公开内容人人可见。** 不要粘贴项目路径、用户名、账户、密钥、带签名的下载地址、原始日志、数据库、客户素材或未公开的设计。截图请先检查标题栏、最近路径和缩略图。安全问题请使用私密入口。

## 提交代码或文档

1. 阅读[功能范围](docs/guide/FEATURES.md)和[构建说明](BUILD.md)。较大改动先用公开可描述的使用场景讨论目标。小型文案修正可以直接提交。
2. Fork 仓库，从最新的 `main` 建一个主题分支。一次只做一个可独立审阅的改动，尽量避免无关格式化。
3. 按 [BUILD.md](BUILD.md) 准备 Windows x64 工具链。使用独立测试目录和新资料库，保留原件及旧库。无需为文档修改构建整个程序。
4. 按下表验证改动。写清实际测试范围和无法验证的步骤。需要协助时可以开草稿 PR。
5. 提交前检查 `git diff --cached` 和 `git diff --cached --check`。在 PR 中写下使用场景、改动、验证结果和用户影响；有关联 Issue 时附上链接。

| 改动 | 建议检查 |
| --- | --- |
| 使用说明、翻译、下载入口 | 在 GitHub 预览 Markdown，点开链接，核对界面名称与版本。新截图只用可公开的素材。 |
| 界面与可用性 | 核对中英文、窄窗、键盘可达性、取消与空状态。 |
| 搜索与浏览 | 提供最小反例和修复后的结果，核对有匹配和无匹配两类输入。避免只对某个文件名、资产包或例句有效的补丁。 |
| 来源、保存、文件处理 | 在可丢弃的副本上核对中断、重开、取消和原件不变。 |
| 依赖和打包 | 说明新增用途、来源、许可和下载或体积影响。不要把构建目录、模型、安装器或机器配置放入提交。 |

### 本机运行

在已准备工具链的仓库根目录打开 PowerShell 7。

```powershell
./build.ps1
./build/app/Shijing.Wpf.exe
```

遇到构建问题请说明失败步骤和已脱敏的短错误信息。公开源码使用通用图标，官方发行版保留项目标识。

## 贡献与许可

只提交你有权以项目许可提供的原创或已获授权的内容。项目代码采用 [Apache-2.0](LICENSE)。请保留适用的版权与归属声明，注明第三方来源及许可，遵守[品牌规范](TRADEMARKS.md)。未经授权不要提交商业资产、模型权重、引擎代码或保密资料。[第三方说明](DEPENDENCIES.md)

## English

[Choose a feedback form](https://github.com/sheeepa/Shijing/issues/new/choose) for setup, bugs, search quality, feature requests or help. Describe the version, what you did, what you expected and what happened. A fictional example is welcome. Public issues and PRs must not contain private assets, raw logs, credentials or personal paths. [Report security concerns privately](SECURITY.md).

For code changes, fork the current `main`, use a focused branch and follow the [Windows build guide](BUILD.md). Test on disposable copies, include a regression case when relevant and list anything you could not test. For documentation, check the rendered text and links. Review the staged diff before submitting. Only contribute material you can share under the applicable [license](LICENSE), preserve credits and follow the [brand policy](TRADEMARKS.md).
