# 拾景 Shijing · 轻量版

## 第三方软件与许可

本说明用于核对这份公开测试版实际包含的文件。只列本地文件及其元数据提供的信息。版本号、摘要、组件登记及签名检查均不能代替分发许可。请按各文件对应的许可使用。

- 拾景原始核心代码。项目 NOTICE 记载 Copyright 2026 拾景 Shijing contributors 和 Apache License 2.0，原文见 Notices/NOTICE 与 Notices/LICENSE。该声明不覆盖第三方依赖、模型、引擎或用户资产。
- Windows x64 桌面运行时。随附 Microsoft .NET 和 Windows Desktop 10.0.16 的运行文件，省略可选诊断程序。原始许可与第三方声明见 Notices/DotNet。安装引导程序使用 Windows 的 .NET Framework 4.x，不额外安装开发工具。
- CommunityToolkit.Mvvm 8.4.2。许可证和声明见 Notices/MVVM。Rust 依赖和构建依赖来自锁定的 Cargo 解析，逐项版本和许可见 Notices/Components.txt，每项随附文本见 Notices/Rust。基础程序以静态方式链接对应的 MSVC C 运行库，未另装系统运行库。相关文件适用微软原始许可条件。
- SQLite 3.51.1 由 libsqlite3-sys 0.36.0 的 bundled 源在构建时编入核心。此处的 SQLite 标注来自随附组件表，绑定库条款另见其 Rust 许可。可选解释器自带的 SQLite 与此项分开。
- 轻量本体不含模型与推理环境。下方资料也列出可从本机另装的组件。没有 UE、编辑器插件、素材、用户资料及预建索引。使用引擎、插件和原资产仍需相应权利。参阅 Notices/AI/Index.txt 查看依赖和原文索引。

## 可选组件与独显加速

- 智能搜索从 PyPI 获取 Intel OpenMP 2025.3.1，使用其原始运行文件，适用 Notices/Intel-EULA.txt 和 Intel-Third-Party.txt。MPL 覆盖的 certifi 与 tqdm 源码可在已安装组件的 python/packages 下或 GitHub Release 第三方许可包的 CoveredSource 中获取。

- Search。登记来源 google/embeddinggemma-2，修订 f9972ac22e696a105c482202646979e33e4b5a1e。含模型、CPython 3.13.4、PyTorch 2.9.1 CPU 及推理依赖。解释器许可见组件内 python/LICENSE.txt。各 Python 包的可用元数据和许可随对应包保存。已去除本机安装来源记录、不使用的编译工具和部分开发头文件。
- Caption。登记来源 Qwen/Qwen3-VL-2B-Instruct-GGUF，修订 52d6c8ffea26cc873ac5ad116f8631268d7eb503。含 Q4_K_M 权重、视觉投影和登记为 llama.cpp b13171 的 CPU 后端。LLVM OpenMP 声明见 caption/LICENSE-LLVM-OpenMP。
- Accelerator（不在本体内）。单独的扩展包含 PyTorch 2.9.1+cu128、torchvision 0.24.1+cu128、CUDA 相关二进制和 Vulkan 识图后端。组件内 cuda 下的包目录含可用的许可与声明。驱动和硬件不随包。
- 两个 CPU 组件的启动程序旁随附已核对字节的 Microsoft Visual C++ x64 运行文件 14.44.35211.0。仅在分包副本中组合配套文件，权重未作修改。部分组件的清单按角色重建。未向系统目录复制运行库。
- 两个模型的上述修订均登记为 Apache License 2.0。完整文本见 Notices/AI/Apache-2.0.txt。另附 llama.cpp b13171、sentencepiece 0.2.3、tokenizers 0.23.1 和解释器依赖的许可。MSVC 运行时中英文条款原件为 VC-zh.rtf 与 VC-en.rtf，另附纯文本阅读副本。
- 图像依赖保留包内原文、IJG、libjpeg-turbo 及 libpng 等说明。libwebp 参考条款按 v1.6.0 提供，随包二进制的精确小版本未从本地文件确认。原始第三方声明可能含上游构建目录，与当前用户资料无关。再分发具体组件需遵守各自条款。独显扩展不在本次发行内。

## Third-party software and licenses

This inventory describes the local evaluation files and their recorded metadata. A version, checksum, registration or signature check does not establish redistribution rights. Each file is subject to its applicable terms.

- The project NOTICE identifies the original Shijing core as Copyright 2026 拾景 Shijing contributors under Apache License 2.0. See Notices/NOTICE and Notices/LICENSE. Third-party software, models, engines and user assets retain their own terms.
- Microsoft .NET and Windows Desktop 10.0.16 runtime files are included for Windows x64, excluding the optional dump utility. See Notices/DotNet for the included license and third-party notices. Setup uses the Windows .NET Framework 4.x runtime.
- CommunityToolkit.Mvvm 8.4.2 is accompanied by its license and notices in Notices/MVVM. The locked Cargo graph includes Rust libraries and build dependencies. See Notices/Components.txt and individual texts under Notices/Rust. The core links the MSVC C runtime statically. Microsoft terms apply to the corresponding files.
- SQLite 3.51.1 is compiled into the core from the bundled source of libsqlite3-sys 0.36.0. See the component list and separate Rust binding license. The optional interpreter has a separate SQLite build.
- The light app excludes model weights and AI runtimes. Optional packs are listed below. It contains no UE installation, editor plugin, asset library, user data or prebuilt index. Engine, plugin and asset rights remain separate. See Notices/AI/Index.txt for the dependency and notice index.

## Optional components and GPU acceleration

- Search retrieves Intel OpenMP 2025.3.1 from PyPI under Notices/Intel-EULA.txt and Intel-Third-Party.txt. MPL-covered certifi and tqdm sources are in python/packages after installation and in CoveredSource in the notices archive on GitHub Releases.

- Search. Recorded source google/embeddinggemma-2 at f9972ac22e696a105c482202646979e33e4b5a1e. Includes the model, CPython 3.13.4, PyTorch 2.9.1 CPU and inference dependencies. See python/LICENSE.txt and the available package metadata and notices. Local wheel origin records, an unused compiler and some development headers were omitted.
- Caption. Recorded source Qwen/Qwen3-VL-2B-Instruct-GGUF at 52d6c8ffea26cc873ac5ad116f8631268d7eb503. Includes Q4_K_M weights, the vision projector and the CPU backend recorded as llama.cpp b13171. See caption/LICENSE-LLVM-OpenMP.
- The base app excludes Accelerator. The separate extension contains PyTorch 2.9.1+cu128, torchvision 0.24.1+cu128, CUDA-related binaries and a Vulkan caption backend. See available notices under cuda. Drivers and hardware are separate.
- Each separately packaged CPU executable is paired with verified Microsoft Visual C++ x64 runtime files 14.44.35211.0. Only the packaged copies and role manifests were assembled. Model weights were unchanged. No system-wide runtime was installed.
- Both model revisions are listed under Apache License 2.0. See Notices/AI/Apache-2.0.txt. Texts for llama.cpp b13171, sentencepiece 0.2.3, tokenizers 0.23.1 and interpreter dependencies are included. Original MSVC runtime terms are VC-zh.rtf and VC-en.rtf, with plain-text reading copies.
- This software is based in part on the work of the Independent JPEG Group. See the included IJG, libjpeg-turbo and libpng notices. The libwebp reference license is from v1.6.0. The precise embedded minor version remains unconfirmed. Original third-party notices may refer to upstream build directories. Check the applicable terms before redistributing any component. The GPU extension is excluded from this release.
