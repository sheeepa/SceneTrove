# Unreal Engine project plug-in

## Search in SceneTrove and select in Unreal Editor

1. Build the UE 5.9.0 Win64 SceneTroveBridge source and enable it in a separate test project. Back up first. Keep existing plug-ins intact.
2. Create a test library, link the project or its Content directory, then scan it. Name search works without models. Semantic search needs a compatible local index. Start deep search explicitly.
3. Run `SceneTrove.Connect` in the editor console and approve a private exchange folder outside the project. Choose that same folder under UE → Connect UE exchange folder in SceneTrove. Connecting grants no new source access.
4. Choose a project in the UE menu. Use the short session identifier for duplicate names. Only scanned, available assets from linked sources are eligible. Empty results stay in scope. Choose All linked sources to reset.
5. Select 1–24 saved assets from one project and click → UE or press Alt+B. Check the selection in the Content Browser. Navigation imports nothing and does not save the project. Supported files include .uasset and .umap in project Content or mounted project plug-in Content. Unregistered files, redirectors and ambiguous packages cannot be selected.
6. Right-click one asset in the Content Browser and choose Show in SceneTrove or Show pack in SceneTrove. Rescan after renaming, moving or replacing files. End the session with `SceneTrove.Disconnect` or stop navigation in SceneTrove.

**Test coverage**  Isolated UE 5.9 projects verified plug-in loading, asset registration and selection readback. Automated integration used a test module and a message relay. Direct interaction between unmodified apps, menu clicks, window focus and two visible editors still need interactive verification.

## Scope

The historical test used UE 5.9.0, BuildId 61469031, Windows x64. Use integrations/UnrealEngine/SceneTroveBridge/ in the full source tree or download SceneTroveBridge-UE5.9-Source.zip separately. Verify the release checksums. Neither desktop package ships the engine or a compiled editor module. Use a licensed toolchain in a new isolated test project. Never overwrite a plug-in or modify an engine installation, default profile or existing production project.

### Build from source

Close the new, empty C++ project. Place the source at `Plugins/SceneTroveBridge/SceneTroveBridge.uplugin` under the project, with Source beside the descriptor. Regenerate project files. Build the project's Win64 Development Editor target with the matching engine toolchain. If the editor reports a different BuildId, stop and rebuild from compatible source. Enable only for that test project. Disconnect before disabling the plug-in and preserve the receipts under Saved/SceneTrove.

## FBX and PNG delivery

1. Close the dedicated editor. Build the module under the project’s Plugins folder as described above. Stop on any name conflict. Enable it only in this project.
2. In SceneTrove choose one self-contained static FBX with one material slot and one base-color PNG. Review usage and copying rights. Use distinct short filenames with letters, digits and underscores. Choose Project delivery and history and create an archive. No skeletal meshes, animations or external dependencies are supported in this route.
3. In the isolated editor console enter `SceneTrove.Receive`. Select SceneTroveArchive.json. Verify the destination project, package names, inputs and operation before confirming. The plug-in creates and saves a mesh, material and texture, then requests Content Browser selection. No level instance is placed.
4. Keep the intent and receipt under Saved/SceneTrove. Verify pending results against actual packages before retrying. Do not discard the intent to force a retry. A previous receipt alone cannot confirm current usage.
5. Restart the dedicated project and run `SceneTrove.Verify`. Choose saved.json under the matching operation in Saved/SceneTrove. Check the material slot, texture and selected asset. In SceneTrove select the two original revisions and use Verify a reopen receipt to review the adjacent reopened.json before recording usage.
6. In the Content Browser select the mesh, enter `SceneTrove.Return` and review the matching saved.json. After confirming the three native packages, verify Returned/result.json and collect its adjacent Content folder into a separate managed location. Preserve the mount structure. If you choose a link, keep its source available.
7. Back up before withdrawing anything. Preserve changed, referenced and reused assets. To roll back, restore the pre-import project backup into a separate location.

## Connected delivery and native packages

1. Save the isolated project. Run `SceneTrove.Connect` and choose a private local exchange folder outside the project, library and sources. In SceneTrove select the revisions and choose Project delivery and history → Send to a connected project. Select that folder and compare the host, project name and eight-character code.
2. For a native transfer select static mesh entries. The default includes their verified dependencies. Select the complete source group option only if you intend to expand every selected group. Note all mesh entries and review the listed mounts, classes and module requirements. For FBX and PNG use the single-slot limits above.
3. After approving the send, drop the manifest onto the **Content root** in the receiving Content Browser or choose SceneTroveArchive.json with `SceneTrove.Receive`. Review the destination and the proposed additions and reuses in UE within five minutes. Confirm in the editor. Avoid subfolders, collections and scene views. Use `SceneTrove.Disconnect` to stop receiving.
4. Reopen the project and run `SceneTrove.Verify` for that operation. In SceneTrove select **all expanded mesh entries** for a whole-group receipt. Review the matching reopened.json. Counts include dependencies. Registered usage refers to that verification time.

Use trusted standalone .uasset files saved by the indicated engine build under their original `/Game` mounts. This route covers static meshes, materials and Texture2D, up to 64 MiB per file, 64 files and 128 MiB per operation. Maps, scripts, soft references, external mounts, missing modules and separate bulk files fall outside the supported route. No module is enabled automatically. Resolve conflicts, edits or pending operations before proceeding.

## Batch return from the Content Browser

Save your changes and select one or more static meshes. Right-click and choose **Add to SceneTrove**. Confirm the selection, dependencies, size, copy rights and new destination. The adapter places native copies under `Saved/SceneTrove/<operation>/Returned/Content` and records their digests in the adjacent result.json. In SceneTrove choose that Content folder and review collection into a new managed directory. A renamed copy retains the Content layer. If you choose a link, keep the source available. Keep partial folders and receipts for reconciliation after an interruption.

## Historical test scope

The production binary and test binary have distinct evidence. Startup and exit are checked on the production module. The isolated test build uses the same implementation to read two manually selected archives and one connected transfer, import, save, restart with the inputs detached, select the object and export the packages. A separate check exercised native dependencies, group transfer, actual multi-selection, menu registration, refusal after edits and batch return. Interactive prompts, manual drag and drop, general-purpose rollback, multi-slot models, other versions and existing projects remain outside the verified scope.

Review [connected delivery](session.md) and [foreground CPU search](indexing.md).
