[← 拾景主页](../../README.md) · [更新日志](../../CHANGELOG.md) · [当前功能](FEATURES.md) · [English](#english)

# 拾景开发路线图

拾景希望让场景美术在自己的电脑上找到合适的物件，看清来源、尺寸和依赖，再把选材带到下一步制作。

想先知道**今天能用什么**，请看[当前版本的功能与限制](FEATURES.md)。下面按优先级列出方向。计划会根据实际使用反馈调整，不承诺版本号或交付日期。

## 已发布 · 1.0.0-beta.14

- [x] Windows x64 安装版和便携版，支持中文与英文界面。
- [x] 链接本机 UE 素材目录，浏览缩略图、查看来源和尺寸、按名称或路径查找。
- [x] 启用可选组件后，使用中文、英文或参考图在本机搜索。图片说明可单独选装。
- [x] 收藏、加入选材篮、比较 2 至 4 件物件，保存和重开场景方案。
- [x] 在写入前了解 UE 工程的依赖风险。当前公开版仅支持只读预查。

[下载公开测试版](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.14) · [第一次安装](START.md) · [跟着案例选材](WORKFLOW.md)

## 下一步 · 让更多素材进入同一个图库

| 优先方向 | 希望解决的问题 |
| --- | --- |
| glTF / GLB | 直接浏览这些格式的模型，查看预览和尺寸，并与 UE 物件一起比较、保存方案 |
| OBJ / MTL、FBX | 先覆盖常见静态物件，帮助找到关联材质和缺失贴图 |
| 图片与纹理 | 逐步支持 PNG、JPEG、TGA、EXR、HDR 等文件的独立浏览，区分参考图、贴图和封面 |
| 软件架构与扩展 | 让更多格式和工具可以接入，后续提供插件开发指南与示例 |
| 安装与资料管理 | 清楚展示下载进度、失败原因，以及暂停、继续和解除链接的影响 |

**格式支持会按能力分别公布。** 识别文件、生成预览、参与搜索和导入引擎是不同能力。当前主页里的 [Poly Haven 演示](CREDITS.md)使用离线准备的素材，beta.14 还不能直接打开 glTF。

## 持续改进 · 更准确地找到目标

- 在中英文描述和图片搜索里，减少把零件当成整件的情况。
- 改善跨资产包查找、排除条件和相似候选的排列。
- 让用户分清哪些物件还没建好索引、哪些不在当前范围、哪些没有可靠匹配。
- 探索按形状、风格和场景参考图辅助选材，保留人工选择与修改的空间。

如果搜「完整木门」却只看到门把手，请用[搜索反馈表](https://github.com/sheeepa/Shijing/issues/new?template=03-search.yml)告诉我们你想找什么、看到了什么。用文字描述即可。

## 规划中 · 从整理到制作

**资产管理**

- 查看模型、贴图、材质和方案之间的关联，区分相似资产与不同版本。
- 记录来源、作者和使用许可，帮助团队在交付前复核。
- 提供可复用的项目规范和整理工具。

**美术生产与 UE**

- 贴图用途检查、通道打包、批量命名和材质匹配建议。
- 在批量处理前预览改动、冲突和影响范围。
- 改进 UE 依赖报告，让美术更容易找到需要处理的物件。
- 评估更深入的 UE 集成。工程写入和恢复能力需单独验证，当前保持只读。

## 长期探索

Blender 与更多交换格式、交互式三维预览、跨工具工作流、第三方插件和团队协作。欢迎说明哪一项会省去你日常最费时的一步。

[提出功能建议](https://github.com/sheeepa/Shijing/issues/new?template=04-feature.yml) · [参与贡献](../../CONTRIBUTING.md) · [常见问题](FAQ.md)

## English

**Available now** — The [Windows public beta](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-beta.14) browses local UE libraries, supports optional text and image search, compares picks, saves scene plans and checks project dependencies in read-only mode.

**Next priorities** — Browse additional formats, starting with glTF and GLB. Explore static OBJ/MTL and FBX assets, independent texture browsing, clearer setup and source management, and easier extension development. Format support will be listed separately for preview, search and import.

**Ongoing goals** — Improve relevance across packs and languages, distinguish whole objects from parts, handle exclusions more reliably and explain incomplete results.

**Planned and exploratory work** — Asset relationships, versions and provenance, texture processing, naming, material checks, reusable workflows, deeper UE integration, Blender support and community extensions. These are directions with no promised release dates.

[English guide](EN.md) · [Changelog](../../CHANGELOG.md) · [Suggest a feature](https://github.com/sheeepa/Shijing/issues/new?template=04-feature.yml)
