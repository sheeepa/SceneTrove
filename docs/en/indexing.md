# Indexing and resource controls

The local model encodes queries and catalog documents separately. Compatibility depends on the model and its input processing. Available source previews, descriptions and indexed views determine coverage.

## Build, pause and verify

1. In Offline models, select an existing verified component or reuse an enabled component folder. Review its origin and license. Keep shared directories accessible.
2. Only after enabling a compatible runtime, verify your local Hugging Face folder if using separate weights. Leave its files unchanged and omit repository scripts.
3. Build or resume an index. Pause, cancel or resume through the task controls. Correct low storage or missing components before retrying. The library switches only after checking permissions, coverage and the new generation. Align encodings before a multi-library semantic query.
4. Search by description or select one local reference image. To combine them, type a modifier before choosing the image. Suggestions can return the wrong subject or miss a relevant one. Check names, dimensions and previews. Deep search requires an explicit request.
5. Release idle workers or disable the component. Indexes and confirmed catalog edits remain. Roll back only to a verified compatible generation, then search again. Access is checked again. Resolve every shared reference before removing files.

## Switch, recover and roll back

Choose Build or resume an index. The library checks access and input revisions before switching indexes. A legacy index remains readable with its matching component, unchanged inputs and valid access. Rebuild in a separate generation to update the encoding. Align all participating libraries before running a combined semantic search. Restored backups also require fresh source approval and a new index. Exclusion results need review. Choose Deep explicitly to request further checks. Only verified checkpoints can resume. Switching invalidates old pages. Rollback requires a compatible prior model and both indexes. Queries use the CPU. Busy editors or insufficient capacity may defer background work.

## Search alongside an editor

With an index already available, choose Allow CPU search beside the current UE editor in Offline models. This opt-in is specific to one editor instance and the open library. Finish compiling first. Starting a worker requires at least 12 GiB available physical memory and 16 GiB commit headroom. Name search remains available if resources are busy.

Only single foreground CPU requests use this permission. Existing client and asset grants still apply. No project data is read. This choice does not authorize deep review, GPU inference, a model change or background indexing alongside UE. Revoke the permission from the same panel. Review again after changing components or closing the library.

See [multimodal search](smart.md) to interpret results. Until verification succeeds, use [name search](filter.md).
