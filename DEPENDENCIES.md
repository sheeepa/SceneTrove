# 第三方软件与对应源码 / Third-party software and sources

拾景的 Apache-2.0 授权仅涵盖项目自有代码。第三方文件、预训练模型、系统运行库和上游商标沿用各自条款。官方测试版为 Windows x64 未签名程序。第三方声明随程序放在 Notices 中，发行附件 Third-Party-Notices.zip 同时提供以下索引和对应源码。

The Apache-2.0 grant covers original project code. Upstream terms remain in force for third-party libraries, model files and system runtimes. See Notices in the application and Third-Party-Notices.zip in this release. The source and dependency indexes below also apply to components installed on demand.

## 源码与许可获取 / Source availability

- Mozilla Public License 2.0 覆盖的 certifi 2026.11.20 和 tqdm 4.70.1 文件以源代码形式随组件提供。对应的源文件、CA 数据、原始许可和附属声明也随第三方声明压缩包提供。解压后查看 CoveredSource/certifi、CoveredSource/tqdm 和 Notices/MPL-2.0.txt。上游的 MIT 部分继续遵守 MIT 条款。
- The exact certifi and tqdm source files used in the component are provided under their applicable MPL-2.0 and MIT terms, including the CA bundle. Obtain them at no additional charge from CoveredSource in [the notices archive](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Third-Party-Notices.zip), or in python/packages inside the installed Search component. See [MPL 2.0](https://www.mozilla.org/MPL/2.0/) and the upstream notices.
- Rust 使用锁定的 Cargo 版本。见 Notices/Components.txt、Notices/Rust 和仓库 native/Cargo.lock。对应版本与来源见下表。SQLite 使用 libsqlite3-sys 附带源码，[SQLite](https://www.sqlite.org/copyright.html) 及绑定库各自适用原条款。
- Windows Desktop and .NET 10.0.16 ship with upstream terms in Notices/DotNet. [Runtime](https://github.com/dotnet/runtime/tree/v10.0.16) · [WPF](https://github.com/dotnet/wpf/tree/v10.0.16) · [CommunityToolkit.Mvvm](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2) 8.4.2, see Notices/MVVM.
- Search uses [CPython 3.13.4](https://www.python.org/downloads/release/python-3134/), PyTorch CPU and dependencies. Notices/AI/Index.txt lists original notices and provenance. NumPy's license includes the OpenBLAS and GCC runtime terms. Image library and SSL notices are included. This software is based in part on the work of the Independent JPEG Group. See the supplied Pillow and IJG notices. The exact libwebp minor version is not established.
- Caption uses [llama.cpp b13171](https://github.com/ggml-org/llama.cpp/tree/b13171) and the LLVM OpenMP runtime. See Notices/AI/llama.cpp.txt and Caption-01-caption.txt. No GPU runtime, engine, Unreal Editor module, UE asset or user library is provided.
- Windows 运行依赖包含微软 VC143 的应用本地运行文件和第三方轮子中的运行文件。保留微软文件的原有权利与声明。参见 Notices/AI/VC-zh.rtf、VC-en.rtf 以及 [Microsoft 分发清单](https://learn.microsoft.com/en-us/visualstudio/releases/2022/redistribution)。这些文件仅用于支持本应用，不单独许可为其他产品的运行库。Microsoft terms govern the Microsoft runtime, independently of this repository's code license.
- [Intel OpenMP 2025.3.1](https://pypi.org/project/intel-openmp/2025.3.1/) is obtained separately from PyPI by the user after consent. Its two DLLs are excluded from the hosted Search runtime. See Notices/Intel-EULA.txt and Intel-Third-Party.txt before downloading. These terms apply only to the corresponding third-party materials.
- [EmbeddingGemma 2](https://huggingface.co/google/embeddinggemma-2/tree/f9972ac22e696a105c482202646979e33e4b5a1e) includes configuration and tokenizer files used under Apache-2.0. [Qwen3-VL 2B GGUF](https://huggingface.co/Qwen/Qwen3-VL-2B-Instruct-GGUF/tree/52d6c8ffea26cc873ac5ad116f8631268d7eb503) is also listed as Apache-2.0. Weights and projection data are fetched from the selected model repository. Components.json specifies the exact revisions, lengths and hashes.
- Packaging changes include omitting development and local-origin metadata, arranging private dependencies by component, and separating the upstream downloads from the runtime containers. Original numerical weights are not modified. Official files use original branding. The public code snapshot substitutes a neutral glyph and omits private build infrastructure.

## Python packages

| Component and release | Upstream metadata |
|---|---|
| [anyio 4.12.1](https://pypi.org/project/anyio/4.12.1/) | MIT |
| [certifi 2026.11.20](https://pypi.org/project/certifi/2026.11.20/) | MPL-2.0 |
| [charset-normalizer 3.5.3](https://pypi.org/project/charset-normalizer/3.5.3/) | MIT |
| [click 8.4.2](https://pypi.org/project/click/8.4.2/) | BSD-3-Clause |
| [cloudpickle 3.1.3](https://pypi.org/project/cloudpickle/3.1.3/) | BSD-3-Clause |
| [colorama 0.4.6](https://pypi.org/project/colorama/0.4.6/) | See included license |
| [filelock 4.5.1](https://pypi.org/project/filelock/4.5.1/) | MIT |
| [fsspec 2026.9.0](https://pypi.org/project/fsspec/2026.9.0/) | BSD-3-Clause |
| [h11 0.16.0](https://pypi.org/project/h11/0.16.0/) | MIT |
| [httpcore 1.0.9](https://pypi.org/project/httpcore/1.0.9/) | BSD-3-Clause |
| [httpx 0.28.1](https://pypi.org/project/httpx/0.28.1/) | BSD-3-Clause |
| [huggingface_hub 1.33.0](https://pypi.org/project/huggingface_hub/1.33.0/) | Apache-2.0 |
| [idna 3.22](https://pypi.org/project/idna/3.22/) | BSD-3-Clause |
| [Jinja2 3.1.6](https://pypi.org/project/Jinja2/3.1.6/) | See included license |
| [MarkupSafe 3.0.4](https://pypi.org/project/MarkupSafe/3.0.4/) | BSD-3-Clause |
| [mpmath 1.3.0](https://pypi.org/project/mpmath/1.3.0/) | BSD |
| [networkx 3.7](https://pypi.org/project/networkx/3.7/) | BSD-3-Clause |
| [numpy 2.3.5](https://pypi.org/project/numpy/2.3.5/) | Copyright (c) 2005-2025, NumPy Developers. |
| [packaging 26.4](https://pypi.org/project/packaging/26.4/) | Apache-2.0 OR BSD-2-Clause |
| [pillow 13.0.0](https://pypi.org/project/pillow/13.0.0/) | MIT-CMU |
| [protobuf 6.33.5](https://pypi.org/project/protobuf/6.33.5/) | 3-Clause BSD License |
| [PyYAML 6.0.4](https://pypi.org/project/PyYAML/6.0.4/) | MIT |
| [regex 2026.12.10](https://pypi.org/project/regex/2026.12.10/) | Apache-2.0 AND CNRI-Python |
| [requests 2.34.2](https://pypi.org/project/requests/2.34.2/) | Apache-2.0 |
| [safetensors 0.8.0](https://pypi.org/project/safetensors/0.8.0/) | See included license |
| [sentencepiece 0.2.3](https://pypi.org/project/sentencepiece/0.2.3/) | Apache-2.0 |
| [sympy 1.14.0](https://pypi.org/project/sympy/1.14.0/) | BSD |
| [tokenizers 0.23.1](https://pypi.org/project/tokenizers/0.23.1/) | See included license |
| [torch 2.9.1](https://download.pytorch.org/whl/cpu/torch/) | BSD-3-Clause |
| [torchvision 0.24.1+cpu](https://download.pytorch.org/whl/cpu/torchvision/) | BSD |
| [tqdm 4.70.1](https://pypi.org/project/tqdm/4.70.1/) | MPL-2.0 AND MIT |
| [transformers 5.21.1](https://pypi.org/project/transformers/5.21.1/) | Apache 2.0 License |
| [typer 0.21.1](https://pypi.org/project/typer/0.21.1/) | MIT |
| [typing_extensions 4.16.0](https://pypi.org/project/typing_extensions/4.16.0/) | PSF-2.0 |
| [urllib3 2.8.0](https://pypi.org/project/urllib3/2.8.0/) | MIT |

## Rust dependency sources

Cargo.lock records the source checksums. The release may include notices for build tools and optional or platform-specific crates.

| Crate | License expression |
|---|---|
| [atomic-waker 1.1.2](https://crates.io/crates/atomic-waker/1.1.2) | Apache-2.0 OR MIT |
| [axum 0.8.9](https://crates.io/crates/axum/0.8.9) | MIT |
| [axum-core 0.5.6](https://crates.io/crates/axum-core/0.5.6) | MIT |
| [bitflags 2.13.2](https://crates.io/crates/bitflags/2.13.2) | MIT OR Apache-2.0 |
| [bytes 1.12.2](https://crates.io/crates/bytes/1.12.2) | MIT |
| [cc 1.14.0](https://crates.io/crates/cc/1.14.0) | MIT OR Apache-2.0 |
| [fallible-iterator 0.3.0](https://crates.io/crates/fallible-iterator/0.3.0) | MIT/Apache-2.0 |
| [fallible-streaming-iterator 0.1.9](https://crates.io/crates/fallible-streaming-iterator/0.1.9) | MIT/Apache-2.0 |
| [find-msvc-tools 0.1.18](https://crates.io/crates/find-msvc-tools/0.1.18) | MIT OR Apache-2.0 |
| [foldhash 0.2.0](https://crates.io/crates/foldhash/0.2.0) | Zlib |
| [futures-core 0.3.34](https://crates.io/crates/futures-core/0.3.34) | MIT OR Apache-2.0 |
| [futures-task 0.3.34](https://crates.io/crates/futures-task/0.3.34) | MIT OR Apache-2.0 |
| [futures-util 0.3.34](https://crates.io/crates/futures-util/0.3.34) | MIT OR Apache-2.0 |
| [hashbrown 0.16.1](https://crates.io/crates/hashbrown/0.16.1) | MIT OR Apache-2.0 |
| [hashlink 0.11.1](https://crates.io/crates/hashlink/0.11.1) | MIT OR Apache-2.0 |
| [http 1.6.0](https://crates.io/crates/http/1.6.0) | MIT OR Apache-2.0 |
| [http-body 1.1.0](https://crates.io/crates/http-body/1.1.0) | MIT |
| [http-body-util 0.1.5](https://crates.io/crates/http-body-util/0.1.5) | MIT |
| [httparse 1.10.1](https://crates.io/crates/httparse/1.10.1) | MIT OR Apache-2.0 |
| [httpdate 1.0.4](https://crates.io/crates/httpdate/1.0.4) | MIT OR Apache-2.0 |
| [hyper 1.13.1](https://crates.io/crates/hyper/1.13.1) | MIT |
| [hyper-util 0.1.22](https://crates.io/crates/hyper-util/0.1.22) | MIT |
| [itoa 1.0.19](https://crates.io/crates/itoa/1.0.19) | MIT OR Apache-2.0 |
| [libsqlite3-sys 0.36.0](https://crates.io/crates/libsqlite3-sys/0.36.0) | MIT |
| [matchit 0.8.4](https://crates.io/crates/matchit/0.8.4) | MIT AND BSD-3-Clause |
| [memchr 2.8.4](https://crates.io/crates/memchr/2.8.4) | Unlicense OR MIT |
| [mime 0.3.18](https://crates.io/crates/mime/0.3.18) | MIT OR Apache-2.0 |
| [mio 1.2.6](https://crates.io/crates/mio/1.2.6) | MIT |
| [percent-encoding 2.3.2](https://crates.io/crates/percent-encoding/2.3.2) | MIT OR Apache-2.0 |
| [pin-project-lite 0.2.19](https://crates.io/crates/pin-project-lite/0.2.19) | Apache-2.0 OR MIT |
| [pkg-config 0.3.34](https://crates.io/crates/pkg-config/0.3.34) | MIT OR Apache-2.0 |
| [proc-macro2 1.0.107](https://crates.io/crates/proc-macro2/1.0.107) | MIT OR Apache-2.0 |
| [quote 1.0.47](https://crates.io/crates/quote/1.0.47) | MIT OR Apache-2.0 |
| [rusqlite 0.38.0](https://crates.io/crates/rusqlite/0.38.0) | MIT |
| [serde 1.0.230](https://crates.io/crates/serde/1.0.230) | MIT OR Apache-2.0 |
| [serde_core 1.0.230](https://crates.io/crates/serde_core/1.0.230) | MIT OR Apache-2.0 |
| [serde_derive 1.0.230](https://crates.io/crates/serde_derive/1.0.230) | MIT OR Apache-2.0 |
| [serde_json 1.0.157](https://crates.io/crates/serde_json/1.0.157) | MIT OR Apache-2.0 |
| [serde_path_to_error 0.1.20](https://crates.io/crates/serde_path_to_error/0.1.20) | MIT OR Apache-2.0 |
| [shlex 2.0.1](https://crates.io/crates/shlex/2.0.1) | MIT OR Apache-2.0 |
| [slab 0.4.12](https://crates.io/crates/slab/0.4.12) | MIT |
| [smallvec 1.16.6](https://crates.io/crates/smallvec/1.16.6) | MIT OR Apache-2.0 |
| [socket2 0.6.7](https://crates.io/crates/socket2/0.6.7) | MIT OR Apache-2.0 |
| [syn 2.0.119](https://crates.io/crates/syn/2.0.119) | MIT OR Apache-2.0 |
| [syn 3.0.10](https://crates.io/crates/syn/3.0.10) | MIT OR Apache-2.0 |
| [sync_wrapper 1.0.3](https://crates.io/crates/sync_wrapper/1.0.3) | Apache-2.0 |
| [tokio 1.54.2](https://crates.io/crates/tokio/1.54.2) | MIT |
| [tokio-macros 2.7.2](https://crates.io/crates/tokio-macros/2.7.2) | MIT |
| [tower 0.5.3](https://crates.io/crates/tower/0.5.3) | MIT |
| [tower-layer 0.3.3](https://crates.io/crates/tower-layer/0.3.3) | MIT |
| [tower-service 0.3.3](https://crates.io/crates/tower-service/0.3.3) | MIT |
| [unicode-ident 1.0.27](https://crates.io/crates/unicode-ident/1.0.27) | (MIT OR Apache-2.0) AND Unicode-3.0 |
| [vcpkg 0.2.15](https://crates.io/crates/vcpkg/0.2.15) | MIT/Apache-2.0 |
| [windows 0.62.2](https://crates.io/crates/windows/0.62.2) | MIT OR Apache-2.0 |
| [windows-collections 0.3.2](https://crates.io/crates/windows-collections/0.3.2) | MIT OR Apache-2.0 |
| [windows-core 0.62.2](https://crates.io/crates/windows-core/0.62.2) | MIT OR Apache-2.0 |
| [windows-future 0.3.2](https://crates.io/crates/windows-future/0.3.2) | MIT OR Apache-2.0 |
| [windows-implement 0.60.2](https://crates.io/crates/windows-implement/0.60.2) | MIT OR Apache-2.0 |
| [windows-interface 0.59.3](https://crates.io/crates/windows-interface/0.59.3) | MIT OR Apache-2.0 |
| [windows-link 0.2.1](https://crates.io/crates/windows-link/0.2.1) | MIT OR Apache-2.0 |
| [windows-numerics 0.3.1](https://crates.io/crates/windows-numerics/0.3.1) | MIT OR Apache-2.0 |
| [windows-result 0.4.1](https://crates.io/crates/windows-result/0.4.1) | MIT OR Apache-2.0 |
| [windows-strings 0.5.1](https://crates.io/crates/windows-strings/0.5.1) | MIT OR Apache-2.0 |
| [windows-sys 0.61.2](https://crates.io/crates/windows-sys/0.61.2) | MIT OR Apache-2.0 |
| [windows-threading 0.2.1](https://crates.io/crates/windows-threading/0.2.1) | MIT OR Apache-2.0 |
| [zmij 1.0.23](https://crates.io/crates/zmij/1.0.23) | MIT |

## Optional upstream files

See [Components.json](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-beta.14/Components.json) for model and runtime identities. The compatibility metadata for an optional local GPU pack is not a distribution of CUDA or a device driver.
