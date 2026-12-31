# 本机智能搜索 / Local semantic search

本版识别经核验的 .stpack 组件和 .stmodel 权重说明。仅改扩展名不能通过内容核验。

Use verified .stpack components and .stmodel descriptors. File names alone cannot establish trust.

## 启用之前

- 初次使用可以直接跳过。名称、已确认标签、筛选、普通查看与取回原件不依赖模型。不要为此修改系统 Python。
- Windows 包不含权重、Python、PyTorch、Transformers 或 GPU 运行包，也不会自动下载。需要已经核实过的完整离线检索组件，包含配套 Python 环境和模型文件。只有单独权重、任意 Python 环境或项目脚本无法启动本版推理。没有合规组件时保持关闭。
- [Google 指定修订的模型卡](https://huggingface.co/google/embeddinggemma-2/blob/f9972ac22e696a105c482202646979e33e4b5a1e/README.md) 对本版 EmbeddingGemma 2 标注 [Apache-2.0](https://gemma.ai/resources/apache-2/)。请按原渠道取得模型，保留相应声明。其他 Gemma 版本可能另有条款。Python、PyTorch、分词与图片处理等运行组件各有适用许可。请勿分享访问令牌或含私人路径的配置。
- 兼容组件使用 CPython 3.13、CPU 版 PyTorch 2.9.1 和 Transformers 5.21.1。匹配的 EmbeddingGemma 2 修订为 `f9972ac22e696a105c482202646979e33e4b5a1e`。主权重 `model.safetensors` 的 SHA-256 为 `197a32965d4b1105faf060417baa899e193fb73cd401f42ec9295234d5553d79`。程序还会核对其余文件。请勿用改名、重封装或替换校验表的方式混用版本。

## 从导入到回退

1. 在「离线模型」里导入已有检索组件，或选另一份已启用组件的目录。先核对来源、大小和许可。复用会保留对原目录的只读引用，不能把所依赖的目录删掉。
2. 需要更换自备权重时，先启用兼容检索组件，然后核验本地 Hugging Face 目录。目录保留 `config.json`、`model.safetensors`、`tokenizer.json`、`tokenizer.model`、`tokenizer_config.json`、`preprocessor_config.json`、`processor_config.json`、`chat_template.jinja`。不要加入脚本。
3. 选择「建立或继续索引」。索引只使用该库的授权输入。可在任务中暂停、取消或续办，失败时检查空闲空间和组件可用性再恢复。旧代可以在仍兼容且获准时继续读取。新代核验通过才会切换。多个库需要相同的编码版本才能一起进行智能查询。
4. 先尝试一条描述，再试单张本机参考图。文字和图像联合查询需实际选图。展开相似项只展示原次候选，不能证明主体相同。深度搜索需要单独触发。遇到误收或漏收，请核对原图、名称和明确筛选条件。
5. 选择「释放空闲推理进程」可回收空闲工作进程。停用检索组件会保留人工记录和索引。需要时回退到可核实的上一代，随后重新查询。撤权不会因回退而失效。复用组件需先核清所有引用，再处理其文件。

## Before enabling

Skip this step to use local name and attribute search, checks and file export. No system Python change is required. Neither desktop package includes model weights, a Python environment or GPU components. SceneTrove never downloads them automatically. This version needs the complete approved offline search component. A weights folder or a general-purpose Python installation alone cannot enable it.

The [model card for this exact revision](https://huggingface.co/google/embeddinggemma-2/blob/f9972ac22e696a105c482202646979e33e4b5a1e/README.md) identifies [Apache-2.0](https://gemma.ai/resources/apache-2/) for EmbeddingGemma 2. Keep the applicable notices. Other Gemma versions and the separate Python environment and dependencies may have different terms. Use the original distribution channel. Do not share access tokens or private configuration. The verified environment uses CPython 3.13, PyTorch 2.9.1 for CPU and Transformers 5.21.1. The revision, weight checksum and eight expected filenames above apply to both languages.

1. In Offline models, select an existing verified component or reuse an enabled component folder. Review its origin and license. Keep shared directories accessible.
2. Only after enabling a compatible runtime, verify your local Hugging Face folder if using separate weights. Leave its files unchanged and omit repository scripts.
3. Build or resume an index. Pause, cancel or resume through the task controls. Correct low storage or missing components before retrying. The library switches only after checking permissions, coverage and the new generation. Align encodings before a multi-library semantic query.
4. Search by description or select one local reference image. To combine them, type a modifier before choosing the image. Suggestions can return the wrong subject or miss a relevant one. Check names, dimensions and previews. Deep search requires an explicit request.
5. Release idle workers or disable the component. Indexes and confirmed catalog edits remain. Roll back only to a verified compatible generation, then search again. Access is checked again. Resolve every shared reference before removing files.
