# Configure offline models

Name search works offline without a model. In Offline models select a verified .stpack archive, a compatible .stmodel data descriptor or a currently enabled component subfolder under another library’s Components folder. Reuse is read-only and requires separate approval. No weights are included.

## Before enabling

Skip this step to use local name and attribute search, checks and file export. No system Python change is required. Neither desktop package includes model weights, a Python environment or GPU components. SceneTrove never downloads them automatically. This version needs the complete approved offline search component. A weights folder or a general-purpose Python installation alone cannot enable it.

The [model card for this exact revision](https://huggingface.co/google/embeddinggemma-2/blob/f9972ac22e696a105c482202646979e33e4b5a1e/README.md) identifies [Apache-2.0](https://gemma.ai/resources/apache-2/) for EmbeddingGemma 2. Keep the applicable notices. Other Gemma versions and the separate Python environment and dependencies may have different terms. Use the original distribution channel. Do not share access tokens or private configuration. The verified environment uses CPython 3.13, PyTorch 2.9.1 for CPU and Transformers 5.21.1.

## Verify the component and weights

Enable the complete compatible search component before verifying a local Hugging Face folder in Offline models. Check origin, revision, available space and terms. Leave all eight files intact. Do not add scripts or change file names or checksums.

EmbeddingGemma 2 revision `f9972ac22e696a105c482202646979e33e4b5a1e`. The expected SHA-256 of `model.safetensors` is `197a32965d4b1105faf060417baa899e193fb73cd401f42ec9295234d5553d79`. Other files are checked separately.

```text
config.json
model.safetensors
tokenizer.json
tokenizer.model
tokenizer_config.json
preprocessor_config.json
processor_config.json
chat_template.jinja
```

Separate weights are verified in place. Do not remove a shared component in use by other libraries. Recheck after a folder or grant changes. Caption generation and GPU indexing are disabled in this release.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Local components** · Local model | Check compatible .stpack or .stmodel files and matching weight directories. Reuse installed components read-only and enable or disable them. Search needs the complete EmbeddingGemma 2 component. | Offline models |
| **Index maintenance** · Local model | Choose a profile, start or resume indexing and opt into incremental updates. Inspect coverage and progress, pause, cancel, retry or resume verified checkpoints. | Offline models / Tasks |
| **Index generations** · Local model | Check inputs and permissions before switching. Roll back to a verifiable previous model and index. Keep embedding spaces separate, retaining indexes and edits when disabled. | Offline models › Current and previous |
| **Foreground CPU queries** · Local model | Start inference on demand and release idle workers. Grant revocable foreground search for this session with one idle UE editor. Use name search when resources are low. | Offline models › Allow CPU lookup |
| **Saved AI proposals** · Limited | Accept, reject or defer previous title, description and tag suggestions. New caption generation and GPU indexing are disabled in this build. | Organize › AI suggestions |
