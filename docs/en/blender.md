# Blender add-on and return

**Integration preview**  Module, command, archive and receipt identifiers changed. Host observations refer to earlier builds. This revision has source and desktop protocol checks only. Use the matching plug-in in a separate test project.

## Installation and preparation

Use a separate profile with Blender 5.2.3 LTS on Windows and an empty, newly saved asset file. Review the source and included licenses. In the isolated profile use **Preferences → Add-ons → Install from Disk**, select `SceneTroveBlender.zip` and enable the add-on for that profile only.

## Receive, verify and withdraw

1. Select items with confirmed usage and copying rights. Open Project delivery and history, choose Blender → Prepare a new archive and select a local folder outside the library and sources. Review the names and size. The limits are 32 items, 64 MiB each and 128 MiB total. GLB support covers one static mesh with applied transforms and embedded PNGs. Resolve external references, unsupported formats and naming conflicts in a separate copy.
2. In the dedicated Blender file use File → Import → SceneTrove and choose SceneTroveArchive.json. Review the destination and proposed additions or reuse. Confirmation saves asset data blocks without placing scene instances. Keep the adjacent .blend.scenetrove directory. If an operation was interrupted, keep this directory and project together and verify the original operation before continuing.
3. Close and reopen the file. In the Asset Browser select local assets from one batch and choose Verify. In SceneTrove select the original revisions, choose Verify a reopen receipt and select reopened.json from the corresponding operation folder. Check the source and target before confirming. Project history reports observations made at that time. A later edit may have changed the file.
4. Use Export to SceneTrove in the Asset Browser to return selected items. Collect the new Return folder into a separate managed location. Review counts, duplicates and rights before committing. If you choose to link instead, keep the export folder. Check the mesh, materials and transforms of newly exported GLBs.
5. Back up the project and receipts before withdrawing a batch. Review the operation ID under Withdraw batch. Only unchanged new objects without later references are eligible. Reused objects and the original archive remain. The operation stops on modified files, missing evidence or mismatched receipts. Finish current operations before disabling the add-on. Keep your project and receipt folder.

Earlier evidence covers factory-profile background operations. Interactive menus, physical drag and other Blender versions require separate verification.

## Disconnect and disable

Finish pending work, disconnect SceneTrove and disable the add-on in its isolated profile. Retain projects, archives, receipts and reused assets. For interrupted operations see [Connected delivery](session.md).
