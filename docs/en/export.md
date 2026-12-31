# Retrieve originals and dependencies

Use Copy for an individual original. Before moving a multi-file asset to another location, review dependencies and copying rights for every input.

## Copy and open

- Select one asset, then choose More → Open or copy item details to copy its original name, local path, preview or technical information. The JSON distinguishes pixel dimensions from millimetres and leaves unknown readings null. Copying replaces the current clipboard contents. Ctrl+C still offers the original files to the receiving application.
- Choose Open in default application or Open with to review a model or image in another program. Check its path and origin first. An external application could modify the original. Export a copy if you need to protect it. Neither metadata nor a client command can launch an application.

## Export and interrupted operations

1. Open Details to locate a file, copy originals (Ctrl+C) or use Drag original out to copy into Explorer. The receiving application is responsible for saving. No dependencies are included.
2. Choose Export (Ctrl+E) for selected originals or Include dependencies. Confirm processing rights for every dependency. Resolve missing or uncertain references before retrying. Relative paths are preserved and separate sources use separate folders. Existing folders are never overwritten. A copy of UE files does not prove engine compatibility or dynamic dependencies.
3. After an interruption open More → File history & recovery and select the original parent. Only a verified collection can finish registration. Leave incomplete or changed staging folders intact. Check any existing destination before you retry with a fresh review.

Each batch accepts up to 128 selections, 2,048 files and 30 GiB. ZIP support is limited to unencrypted, single-volume classic ZIP archives up to 256 MiB, 2,048 entries and 512 MiB expanded, with a 250× ratio limit per entry. Links, traversal, case collisions, split archives and ZIP64 are rejected. Non-asset files are skipped. An archive, a database backup and an ordinary export serve different purposes.

Project delivery and history can export selected originals with or without their dependencies to a new folder. The same file list and destination must be reviewed before delegating the copy through MCP. Only the verification result is returned.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **File export** | Export originals or include approved dependencies. Check destination, name conflicts, disk space and rights before writing and verifying a new folder. | Export · Ctrl+E |
| **Transfer history** | Distinguish verified, pending and incomplete batches. Recheck copies and resume eligible registration without duplicating transfers. | File history and recovery |
| **Asset archives** | Archive selected files and dependencies with a manifest. Restore to a fresh directory without automatic linking or permission grants. | Library exchange › Archive |
