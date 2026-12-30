# 常见问题 / Frequently asked questions

[快速开始 / Quick start](QUICKSTART.md) · [兼容性 / Compatibility](guide/Compatibility.md) · [故障恢复 / Recovery](guide/Recovery.md)

### Windows 提示未知发行者怎么办？

**无签名预览版**。Windows 可能显示未知发布者或阻止运行。请从 `sheeepa/Shijing` 的 Releases 页面核对版本与 SHA-256。校验值只能比对文件内容，无法证明发布者身份。保持系统防护开启，来源存疑或系统阻止时请停止。

### 换版本后没有看到原来的库？

安装版、便携版和早期候选可能使用不同的默认位置。选「打开资料库」定位原来的 LibraryData。确认可读备份后再升级。请勿复制正在写入的库、删除锁文件或强行改资料库 ID。

### 没有模型能做什么？为什么搜不到？

按原名、展示名、确认标签和属性查找、普通检查及原件导出均可离线进行。先看当前页面、来源和授权范围，再清除不必要的条件。智能模式需要匹配的离线运行组件及完整索引。跨库时先核对每个库的授权与版本。语义搜索可能漏检或显示相似的不同物件。

### 为什么只看到封面，或模型材质不对？

核对来源盘、文件修订和依赖。复杂材质、动画、压缩扩展和原生工程包不一定能在静态查看器中还原。查看器只读，最终效果请用原生应用确认。

### 如何停用模型、插件或 AI 访问？

在「离线模型」停用组件，按需释放空闲进程。共享组件请先核对其他库的引用。到「AI 访问」撤销连接，并在外部客户端中移除你为拾景添加的条目。宿主中先断开，保留工程与回执，再在该工程里停用适配器。

### 导入中断后可以重发吗？

先用原操作号核对目标、已保存项和回执。未知状态下不要重发或删除已存在的目标。资料库回退无法撤销已经保存到工程的更改。

### Windows shows an unknown publisher. What should I do?

**Unsigned preview.** Windows may show an unknown publisher or block the app. Check the version and SHA-256 against Releases in `sheeepa/Shijing`. A hash checks file contents only. It cannot identify the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file.

### Where is my library after an upgrade?

Installer, portable and prerelease copies can use different defaults. Open the original LibraryData explicitly. Verify a separate backup before upgrading. Avoid copying an active library, removing locks or changing IDs.

### Do I need AI? Why are results missing?

Names, confirmed tags, attributes, checks and original export work without a model. Check your source, scope and filters. Smart mode requires the verified offline component and a compatible index in each library. Similarity can miss the target or show another object.

### Why is there only a cover, or a different material?

Check the source drive and dependencies. A static viewer cannot reproduce every material, animation, compression extension or native project format. Confirm the final appearance in the original application.

### How do I turn off integrations?

Disable the model and release idle workers in Offline models. Check for shared directories before removing anything. Revoke access in the desktop and remove the Shijing command from the client. Disconnect host adapters, preserve projects and receipts, then disable the adapter in its own project.

### Can I send again after an interrupted transfer?

Reconcile the original operation ID with saved objects and receipts first. Preserve uncertain or reused assets. A library rollback cannot undo changes already saved in a project.

[模型 / Models](guide/Notices/Consent.md) · [AI 访问 / MCP](guide/MCP.md) · [故障反馈 / Report an issue](CONTRIBUTING.md)
