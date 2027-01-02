# SceneTrove · Local library

**Fresh installation.** Coming from Shijing? Finish pending work, exit and back up the catalog, originals and projects separately. You can uninstall the old app in Windows Installed apps before installing SceneTrove. Extract portable builds to a new folder. Create a new library, relink originals, set up models and authorize MCP again. Catalogs, tags, indexes, settings and editor receipts do not transfer automatically. Keep old projects separate. Never rename a library marker to force it open. To roll back, use the matching old app and backup.

## First launch

Start App/SceneTrove.Avalonia.exe on Windows x64. The portable build recognizes Portable.json beside App automatically. Choose an empty parent folder to create LibraryData. To reopen, select the LibraryData created by this edition. Switch languages on the opening screen or in More. The runtime is included. **Unsigned release.** Windows may show an unknown publisher or block the app. Check the version and SHA-256 against Releases in `sheeepa/SceneTrove`. A hash checks file contents only. It cannot identify the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file. Keep the previous application and its matching library.

Link one parent folder after checking its scope. Source files stay in place. Packs and selectable assets appear separately. Open More → All files to see supporting files. Indexing is incremental. A listing does not prove complete parsing.

- Ctrl+F focuses search. Enter searches the original name, relative path, title and user tags. Cards show why they matched. Committed batches are searchable during discovery. Retrieve verified originals immediately or wait for dependency checks. Choose Filters for height, type and parts. Advanced filters distinguish width, depth and height. Combine rules with all, any or exclusion. Give a filter a name to save a smart collection. Review unknown readings separately. Saved scene choices remain fixed to their revisions.
- Click to select, double-click or press Enter to inspect. Ctrl and Shift extend the selection. Adjust card size with the slider. Compare two to four items, use Ctrl+B for the basket, and Ctrl+Z for supported recent selection changes. Save choices and alternatives as a scene plan.
- Organize edits tags, aliases, ratings, colors, notes and typed fields. Use / for tag hierarchy. Review differences before applying. Use Undo organization edit in More to recover the previous batch.
- Select items and choose More → Check selection to review dimensions, triangles, slots, dependencies and usage rights. Unknown, alternate, excluded and stale items are grouped separately.
- Inspect Dependencies to review incoming and outgoing edges, missing references, duplicate candidates and version history. Resolve ambiguities explicitly. Repairs use verified copies. License decisions are tied to specific revisions. Verify processing rights for every companion file, including materials, textures and data buffers.
- Use Channels and material on a texture to inspect individual components, tiling, normals, ORM and the preview sphere. Original files stay unchanged.
- Pause and resume from Sources & tasks. Pausing retains the root. Unlink a parent before linking a child. Inspect moved or disconnected sources before reconnecting. Pack boundaries can be renamed, split, merged and corrected.
- Libraries and archives can search selected packs in a closed second library. Cross-library search is read-only. Archives and recovery use new locations. Review conflicts instead of overwriting existing material.

## Versions, data and recovery

- **Portable**  Extract all of SceneTrovePortable.zip into a new folder. Keep Portable.json beside App. UserData stores settings and the default library. Cache holds temporary inference data. Models is the location for optional components of new libraries. You can choose another library and reuse verified models. Keep components still in use.
- **Installer**  Run `SceneTroveSetup.exe` to install for the current user under `%LOCALAPPDATA%\Programs\SceneTrove-beta\1.1.0-beta.1`. Open SceneTrove from Start. For an optional desktop shortcut, pass `SceneTroveDesktop=1` when starting Setup. This build uses separate folders for libraries, settings, cache and models under `%LOCALAPPDATA%\SceneTroveCandidates\1.1.0-beta.1`. This location is separate from earlier installations.
- **Verify**  The outer ReleaseManifest.json lists the build and its limits. SHA256SUMS.txt covers the handoff. Payload.sha256 inside both distributions lists the common files. In More → Version and recovery, check program files and guides, then preview diagnostics. Review the version, mode and architecture before saving JSON to a separate location. There is no automatic upload or online update.
- **Switch builds**  Stop jobs and resolve pending receipts. Close connections and exit. Keep the old program, library and models. Verify the new package separately. If interrupted, keep both folders and verify what completed. For rollback use the older program and its independent pre-upgrade backup. Preserve the upgraded library.
- **Remove**  The installer targets Windows Installed apps. For portable use, keep UserData, Models, Cache and libraries. Remove only verified program files. Keep components in use by other versions, edited client settings and independent backups. Manage host integrations separately.

## Offline models and AI access

### Search across libraries

1. In More, choose Libraries and archives, then Search across libraries. Add a closed LibraryData folder from this edition. Allow 1 to 128 packs per library, up to eight additional libraries. Include the open library only if needed.
2. Name and relative path search works without a model. Smart and Deep use the open library’s approved offline encoder. Each included library must have a current compatible index. Open the owning library separately to build a missing index, close it, then approve it again. You can also deselect it or explicitly switch to Name & path.
3. Use text, one local PNG or JPEG up to 8 MiB, or both. Filter by type, maximum height in millimetres or parts. An exclusion prompt uses model judgment. Check missing evidence and partial results. Semantic modes rank the approved items together and return up to 200 matches.
4. Each result identifies its library, pack and relative path. Open the owning library separately to edit. Cancel a query or revoke a library at any time. Access expires after 30 minutes or on close. Other libraries remain read-only. This permission does not extend to MCP.

### Offline components

Name search works offline without a model. In Offline models select a verified .stpack archive, a compatible .stmodel data descriptor or a currently enabled component subfolder under another library’s Components folder. Reuse is read-only and requires separate approval. No weights are included.

Read [Offline models and terms](Notices/Consent.md) first. You need the verified local search component before selecting EmbeddingGemma 2 weights. A weights folder alone cannot run inference. To reuse native weights, choose Verify a local Hugging Face model folder. This build accepts the verified set of eight files only, including config.json, model.safetensors, tokenizer and preprocessing files. Keep the folder intact and free of scripts. It is verified in place. Legacy GGUF descriptions and GPU indexing remain disabled pending validation.

Choose Build or resume an index. The library checks access and input revisions before switching indexes. A legacy index remains readable with its matching component, unchanged inputs and valid access. Rebuild in a separate generation to update the encoding. Align all participating libraries before running a combined semantic search. Restored backups also require fresh source approval and a new index. Exclusion results need review. Choose Deep explicitly to request further checks. Only verified checkpoints can resume. Switching invalidates old pages. Rollback requires a compatible prior model and both indexes. Queries use the CPU. Busy editors or insufficient capacity may defer background work.

Use Smart or Deep for Chinese and English. Deep applies to one explicit search. The selector then returns to Smart. Refreshing does not request a second deep review. Use Back to Smart to restore a valid prior result for the same query. If the grant or index changed, search again. Text searches show confirmed titles equal to the query first. Select Show suggestions to inspect alternatives, related results and exclusions needing review. Switching the view reuses the same ranking. A title match only establishes text equality. Similar objects can have different subjects. Check actual dimensions, type and usage rights.

The model index uses the source preview and available independent camera views. A hit can show the view that contributed its score. Changing a personal cover does not make it an inference input. Rebuild older indexes when idle to add view information. Find similar omits the reference item and retains distinct items with similar images.

 Choose a local PNG or JPEG for image search, up to 8 MiB and 2048 pixels per side. Enter a modifier before selecting an image for a combined search. Find similar starts from the selected item. Visual evidence does not prove identity or usage rights. AI proposals can be accepted, rejected or deferred. No result is valid when evidence is insufficient.

AI access starts off. See MCP.md for stdio setup. Match the code and approve only the intended packs. Approve thumbnails, tag and display name edits with undo, and export preflight separately. Verify the same client on reconnection, select its earlier identity and approve the same scope for receipt access. External clients may send data to remote providers. Revocation cannot retrieve previously disclosed results.

## Width, color and format

In the gallery choose **Filters**. Enter width and height limits separately in millimetres. For a 90 cm width limit, enter 900. Items with unknown width do not meet it. **Color & format** shows available measurements and missing evidence for this scope and type. Choose a color or format, then apply. Reset clears the conditions.

A dominant color comes from alpha-weighted source pixels or one verified base color map. Viewport lighting, custom covers and manual color labels stay separate. Untagged files use encoded values. Declared linear colors are grouped in sRGB. Fully transparent images, control channels, unsupported color profiles, multiple base maps and floating-point environment maps can have unknown color. Rescan after changing a texture.

The viewer supports common JPEG, PNG, TGA and Radiance HDR files and single-part scanline EXR images. Non-interlaced 16-bit PNG retains source values. The EXR reader accepts verified BGR and ABGR half- and single-precision samples. Mixed channel depths, incomplete or unverified channel lists and some compression methods are unsupported. Exposure compensation affects only display. Rescanning updates old image records while preserving the revision of an unchanged file.

## Manage categories and tags

- Open More → Categories and tags. Select tags or categories. Counts include visible items only. Each item counts once per parent. Order by usage, full path or recent vocabulary edits. Start typing during a batch edit to see suggestions.
- Enter a full path such as Furniture/Chairs. Select a tag to edit its library aliases and #RRGGBB color. Each alias points to one tag. An existing item alias still applies only to that item. Tag colors and item colors are independent.
- Use a new destination to rename or move a branch. Merge into an existing path. Resolve conflicts and review both values and visible counts first. Children follow. Personal decisions and pack exceptions stay in place. Search and smart collections use the new path. Category tree includes descendants. Use the vocabulary menu to undo the latest change.
- Export JSON writes Vocabulary.json with a categories array of paths and a tags array of objects with path, aliases and color. Import adds new terms and extends existing aliases. Exports include visible paths in use and omit personal aliases, counts and rename history. Use UTF-8 with at most 4 MiB and 2,048 definitions. Review the file before sharing.

## Edit a selection in a spreadsheet

1. Select 1–128 items in one library and open More → Metadata exchange · CSV / JSON. Export a sample first. The new Metadata-ID folder contains IDs, revisions, original names and personal metadata, including any private notes.
2. Edit a UTF-8 comma-separated table with headers or a JSON array of row objects. Each file can hold up to 4 MiB, 128 records and 32 columns. Keep library_id, asset_id and revision as text. A sheet without asset IDs and revisions can use a unique original name within the selection.
3. Import and map or skip each column. Try the headers name,title,category,tags,rating. Separate tags with semicolons to add several. Ratings run from 1 to 5. Aliases apply to the individual item. Keep the sample JSON arrays for aliases and fields. Compatible numbers convert to the existing unit.
4. Empty cells leave current data in place. To clear a value, leave it empty and list its key in clear. Use semicolons between title, category, description, rating, note and color. Review old and new values before confirming. Duplicate, ambiguous or unmatched rows and incompatible units stop the batch. Preview again after changing the file or the selected records.
5. Undo the last organization change to reverse an import. Originals, source permissions and usage rights stay unchanged. Undo keeps exported files.

## Product packs

Select 1–128 items in a library and choose More → Product packs. An item can be loose or belong to one product. Source groups remain separate browsing and permission boundaries.

- Create a fixed product from selected items, or choose one item and use its source group to include future members. A personal assignment takes precedence for the reviewed revision.
- Assign changes selected items. Merge combines whole products across authorized sources. Dissolve removes membership. No file or project reference is moved. Choose Browse this product to see members.
- Review the product name, author, supplier, URL, date, license notes, evidence, description and shared tags. A manual description or an explicit clear takes precedence. Exclude shared tags or hide a shared description for one item. Each file still requires separate copy permission.
- Check the affected count and the first 128 changes. To undo, return to the first item in the previous edit. Changed revisions or membership may require a fresh review.

## Shared basket and collections

Use Ctrl+B to add items. The main gallery shows available entries from the active library. In **More → Search across libraries**, choose a closed library and approve specific packs. Use **Add** in the results and open **Basket & collections** to review items from the active library and checked libraries. Verify the format, pack and revision before selecting, removing or saving up to 512 items. Closing the search window revokes its grants and keeps the references.

A collection belongs to the current library. External entries store only library ID, asset ID and pinned revision. Approve that library again to resolve them. A later revision stays separate. **Clear visible entries** affects only the references just reviewed. Reopen the basket and review any concurrent change before retrying. Source files stay in place.

Each application data location has one basket. Opening an older library brings its saved basket references into that location once. The old records remain available for rollback. Library backups include that library’s collections. Keep the application data and other libraries separately. If the basket cannot open, preserve its files and check access to the data folder. Search and original retrieval remain available.

## Representations and shared inputs

Open the relationship window from the details panel. **Shared inputs & uses** traces direct and indirect dependencies through material files. A shared resource lists its visible consumers. Empty results mean that no relationship was confirmed within the current scope. Missing files, unparsed formats and host usage can still require verification.

Confirm **Same asset** or **Alternate format** to group matching representations in the gallery. Versions and derived works remain distinct. Change the preferred entry or detach a link as needed. Project files and choices pinned to a revision stay independent. Edits and permissions remain with their original records. Check affected revisions again after a dependency changes.

## Inspect in 3D

Open Details for a parsed static OBJ, glTF, GLB or supported FBX 7.x model and choose View in 3D. Drag to orbit. Right-drag or hold Shift and drag to pan. Scroll to zoom. Use arrows for small adjustments, F to reset and 1–5 for Material, Clay, Wireframe, Face normals and UV checker. Change lighting or isolate a material slot. The inspector reports triangles, distinct vertex positions, known dimensions and mapped files. Unknown source units stay unknown.

Static glTF 2.0 and GLB models with supported opaque materials, normals and UV coordinates use a separate verified reader and an on-demand PBR viewport in Material mode. Maps are limited to 512 pixels on the long edge. Three built-in floating-point environments affect illumination and reflections. Occlusion uses the red channel of an explicitly bound map only. The viewer can derive display tangents. Select a material slot to isolate it. Saving a cover captures the center square. A device or format failure returns to an available still with a reason.

Rescan an existing library to update previews. Supported static OBJ and FBX files can use the Clay material viewport when dependencies, material slots and proportions agree with the source record. Both reads share the 96 MiB limit. The viewer labels generated normals. Classic MTL materials without a declared metal channel use a nonmetallic preview. Existing covers and permissions stay with the unchanged revision.

Compatibility and other inspection modes retain base colors, reduced maps and simplified lighting. Face normals come from geometry. Skeletal meshes, animations, some compression schemes and UE packages have no interactive preview. Limits are 48 MiB for the main file, 96 MiB total and 500,000 triangles. Missing assets, budget limits and damaged meshes show a reason and use an available still. If access or files change, close the window and review the source.

Save view as cover records a square crop in your library for this revision. Restore default cover reverts the choice. The model stays untouched. A preview cannot validate an import into an engine.

## Collect and retrieve files

1. Drop one or more files, folders or a ZIP into the gallery. You can also choose Collect files (Ctrl+O) or More → Collect folders. Link folder registers files in place. Collect makes a new copy at the location you select. Choose a separate local parent outside sources, projects and libraries. Keep an extra 80 GiB free.
2. Review bytes, duplicates, conflicting names and skipped items. Changing the folder name requires another review. The new copy becomes a source after verification. Search by filename with Ctrl+F and Enter. Check All files for supporting items. Keep the original directories and archives separately.
3. Open Details to locate a file, copy originals (Ctrl+C) or use Drag original out to copy into Explorer. The receiving application is responsible for saving. No dependencies are included.
4. Choose Export (Ctrl+E) for selected originals or Include dependencies. Confirm processing rights for every dependency. Resolve missing or uncertain references before retrying. Relative paths are preserved and separate sources use separate folders. Existing folders are never overwritten. A copy of UE files does not prove engine compatibility or dynamic dependencies.
5. After an interruption open More → File history & recovery and select the original parent. Only a verified collection can finish registration. Leave incomplete or changed staging folders intact. Check any existing destination before you retry with a fresh review.

Each batch accepts up to 128 selections, 2,048 files and 30 GiB. ZIP support is limited to unencrypted, single-volume classic ZIP archives up to 256 MiB, 2,048 entries and 512 MiB expanded, with a 250× ratio limit per entry. Links, traversal, case collisions, split archives and ZIP64 are rejected. Non-asset files are skipped. An archive, a database backup and an ordinary export serve different purposes.

## Specification checks

Use More → Custom checks to create, duplicate or edit a preset. Import plain JSON or a .stcheck under the checks menu. Enable it separately. Editing increments the version. Enable the new version before making it the library default. Removing, replacing or disabling a default clears the selection.

Select items and open More → Batch checks and export. Check the readings, units and inclusive limits. Save a report or preset in a new location. Missing readings remain unknown. This UTF-8 JSON example uses an illustrative height range.

```json
{"format":1,"id":"local.height","publisher":"local","version":1,"rules":[{"field":"heightMm","unit":"mm","min":0,"max":800,"required":true}]}
```

Use mm for widthMm, depthMm and heightMm, px for widthPx and heightPx, and count for triangles and slots. Each preset has one to seven distinct fields. A missing optional reading is skipped. Vertex counts, per-channel bit depth and scripts are outside these numeric rules. Originals are unchanged.

## Project preflight and simulation

1. In a test library, select objects and open More → Project delivery and history → Offline review or simulation. Create a simulated UE or Blender target. Specify its version, name and relative destination. Native UE content keeps its mount. Versions and plug-ins are simulation assumptions. Actual host support needs separate verification.
2. Check planned additions, exact matches and blockers. Select a row to see its mapping, dependencies, slots and dimensions. Expand the offline JSON for details. Default preset warnings are separate from required checks. Verify actual usage and copying rights before proceeding.
3. Reopen the menu, select a target by ID and choose Review and simulate delivery. Optionally include whole source groups. Review up to 128 objects and 2,048 files. Reuse requires a matching target, revision, usage terms, dependencies and preset. Conflicts are preserved. Only simulated app records change. This does not start a host, create a scene object or write project files.
4. More → Simulation history can reconnect a specific target. Reconcile pending results using the original operation ID. Avoid resending them. Undo reviews only newly created, unmodified objects without later references. A return list checks known revisions and dependencies. Simulated objects never establish real host usage.
5. Ordinary export or dragging out provides files. The receiving software controls any import, linking, saving and reopening. Simulation never starts a host. The Blender file workflow is described separately.

## Upgrade saved metadata

This build uses library format 4. When opening a format 1–3 library, choose Back up and upgrade. SceneTrove first verifies a snapshot in a separate folder under Backups, even if daily backups are off. Cancelling or a failed backup leaves the earlier schema in place. After upgrading, use the new version. To return to the earlier version, close this app and restore the pre-upgrade snapshot to a separate location in the earlier app. Keep later edits separately.

Batch editing supports up to 128 items. Review changes before applying them. Unspecified fields stay intact. Metadata and the current undo record share a 4 MiB limit. A batch that would exceed the limit is rejected in full. Result cards explain matches on the original name, title, tags, item aliases, category or description.

## Move a library using ZIP

1. Select the items to bring along. In the cross-library tools choose Library migration ZIP with selected files. Choose a separate local destination. Review each original, dependency and permission, then select Back up and create ZIP.
2. Save the SHA-256 digest in the export receipt. SceneTrove.zip includes a complete library snapshot with unselected records, local paths, saved covers and receipts. The ZIP is unencrypted. The migration.json manifest records the selection and omitted keys by source. SHA256SUMS.txt lists the internal digests. Keep all other originals, external libraries, models, working copies and projects separately.
3. Close the original library. At startup choose Migrate or restore, then Restore a library migration ZIP. Choose a trusted file and a new location. Compare the digest to the original receipt. Internal checksums alone cannot authenticate the sender.
4. Review LibraryData and Files in the recovered folder. Select the library, open it and grant access to sources again. If the original folder cannot be reconnected, link the relevant source under Files separately and check its identity. Old references may require review. The library keeps its ID. Only one copy can be writable at a time. Rebuild indexes after verifying the restored data.

One migration accepts 128 picks, 2,043 files including dependencies, a 256 MiB ZIP and a 4 MiB scope manifest. Space estimates include the catalog and its journals. For larger libraries keep an entire database backup and archive files separately in smaller batches. On interruption keep receipts and staging files for review.

## Backup and rollback

When only a source drive goes offline, authorized records show **Offline** and the last check time. You can search, edit tags and view available thumbnails. Reconnect the original drive in Sources and tasks before retrieving files. Revoke offline access to hide those records. If the library itself is disconnected, reconnect it first.

Choose **Back up library** to create a snapshot in Backups or a separate local folder. Keep the whole backup folder together. It covers catalog decisions, custom covers and any migration receipt. Older backups may cover less.

The first change of the day triggers a backup in Backups / Daily. SceneTrove keeps seven by default. Change the automatic backup setting to retain 1 to 90 copies or turn it off. Manual copies are kept separately. Failed snapshots leave previous copies in place. Altered or busy backup sets are skipped.

Back up originals, managed copies, model files and host projects separately. Database recovery does not undo external file changes.

Close beta.15 before importing. Prefer its backup function. From the opening screen choose Migrate or restore and select the old LibraryData or an individual backup. Never move journal files or copy an active database. Select only verified roots and a new location. Check the migration receipt and unresolved records, then rebuild indexes.

Restore into a separate location. Approve sources again after recovery. To roll back, stop jobs and close the new app, keep the new library and receipts and reopen the old library with its original app. Do not point old software at a new library. Before removing a program folder, verify that LibraryData and all managed files are safely backed up elsewhere. No existing Unreal project is modified and no plug-in is installed into a project automatically.

## Blender delivery and return

The tested configuration uses Blender 5.2.3 LTS in background mode on Windows with an empty, dedicated asset file, PNGs and self-contained static GLBs. When available, SceneTroveBlender.zip is a separate add-on outside both Windows packages. SceneTrove does not install it. Use an isolated profile and a new directory. Enable the verified add-on there and save a fresh .blend without scene objects. Interactive menus and mouse use still need human verification.

1. Select items with confirmed usage and copying rights. Open Project delivery and history, choose Blender → Prepare a new archive and select a local folder outside the library and sources. Review the names and size. The limits are 32 items, 64 MiB each and 128 MiB total. GLB support covers one static mesh with applied transforms and embedded PNGs. Resolve external references, unsupported formats and naming conflicts in a separate copy.
2. In the dedicated Blender file use File → Import → SceneTrove and choose SceneTroveArchive.json. Review the destination and proposed additions or reuse. Confirmation saves asset data blocks without placing scene instances. Keep the adjacent .blend.scenetrove directory. If an operation was interrupted, keep this directory and project together and verify the original operation before continuing.
3. Close and reopen the file. In the Asset Browser select local assets from one batch and choose Verify. In SceneTrove select the original revisions, choose Verify a reopen receipt and select reopened.json from the corresponding operation folder. Check the source and target before confirming. Project history reports observations made at that time. A later edit may have changed the file.
4. Use Export to SceneTrove in the Asset Browser to return selected items. Collect the new Return folder into a separate managed location. Review counts, duplicates and rights before committing. If you choose to link instead, keep the export folder. Check the mesh, materials and transforms of newly exported GLBs.
5. Back up the project and receipts before withdrawing a batch. Review the operation ID under Withdraw batch. Only unchanged new objects without later references are eligible. Reused objects and the original archive remain. The operation stops on modified files, missing evidence or mismatched receipts. Finish current operations before disabling the add-on. Keep your project and receipt folder.

## Library filters and exported copies

Cross-library search can combine width and height limits in millimetres with format, main color and asset type. Pixel dimensions do not establish physical width. A missing measurement stays unknown. Search again after changing the scope or revoking access. Expand references to choose an owning library. Similar previews alone never collapse independent files.

Project delivery and history can export selected originals with or without their dependencies to a new folder. The same file list and destination must be reviewed before delegating the copy through MCP. Only the verification result is returned.

## Review and reopen a UE transfer

Use the optional editor module only in a new authorized test project on Windows x64 with UE 5.9.0, BuildId 61469031. Neither Windows package installs it. Read UE.md first. Verify the separate source, distribution channel and editor build.

1. Select one self-contained static FBX and one base color PNG. Review usage and copying rights, the single material slot and the names. In Project delivery and history choose Blender / UE → Prepare a new archive. Use a folder outside the library and its sources.
2. In the dedicated editor enter `SceneTrove.Receive`. Select SceneTroveArchive.json. Confirm the project, operation, names and material mapping. The module saves three packages and requests selection in the Content Browser. Keep the project's Saved/SceneTrove folder.
3. Close and reopen the project. Enter `SceneTrove.Verify` and choose saved.json under the original operation ID. Back in SceneTrove select the two original revisions and choose Blender / UE → Verify a reopen receipt. Select reopened.json beside saved.json. SceneTrove reads the report, project descriptor and three saved packages. Verify the origin of the report before recording it. Project history records an observation at a specific time.
4. To return assets select the mesh in the Content Browser. Use `SceneTrove.Return`, review the same saved.json and confirm the mesh, material and texture. Once result.json appears, collect the complete Returned/Content folder into a separate managed location. Keep the source available if you explicitly choose a link.
5. Stop on a changed target, missing permission, collision, missing receipt or disconnection. Review the original operation and actual project before another action. Check later references and keep an independent backup before withdrawing anything. A library restore cannot undo an import. See UE.md and Recovery.md.

## Reconnect linked sources

When a source goes offline, cached records can remain visible. Reconnect the original location, enable the source again and scan it before retrieving or delivering originals. A different folder at the same path does not establish source identity. Keep the original export if you chose to link to it.

## Reference images and clipboard actions

- Drop one local PNG or JPEG up to 8 MiB into the search field. Other drops still open the collection review. Choose More → Paste reference image or press Ctrl+Shift+V to use a clipboard bitmap or a single image file. Keep the query text to combine image and text. These actions do not start deep review or add the reference to the catalog.
- Select one asset, then choose More → Open or copy item details to copy its original name, local path, preview or technical information. The JSON distinguishes pixel dimensions from millimetres and leaves unknown readings null. Copying replaces the current clipboard contents. Ctrl+C still offers the original files to the receiving application.
- Choose Open in default application or Open with to review a model or image in another program. Check its path and origin first. An external application could modify the original. Export a copy if you need to protect it. Neither metadata nor a client command can launch an application.

## Send to a connected project

1. Create a private local exchange folder outside your library, source files and projects. Avoid shared drives, synchronized folders and locations writable by others.
2. In the new dedicated UE project use `SceneTrove.Connect`. In Blender save the dedicated asset file and choose File → Import → Connect to SceneTrove. Select the folder and check the project name and code. Connecting only advertises the current session and supported inputs.
3. Select the revisions in SceneTrove. In Project delivery and history choose Send to a connected project, then select the same folder. Check the host, version, project and eight-character code. Explicitly select the destination when several projects are available.
4. Verify the files and confirm sending. In UE drag the manifest from the pending-dialog handle to the Content Browser root, or select SceneTroveArchive.json with `SceneTrove.Receive`. In Blender use File → Import → SceneTrove. Review the transfer in the host within five minutes. Import requires separate confirmation. No instance is placed in a scene.
5. Close the project, use `SceneTrove.Disconnect` in UE or choose Disconnect SceneTrove in Blender to end the session. A broken connection never redirects content to another project. Keep the archive and receipts. Reconcile any uncertain operation before starting a new one. Disconnection cannot retrieve earlier copies.

## Search alongside an editor

With an index already available, choose Allow CPU search beside the current UE editor in Offline models. This opt-in is specific to one editor instance and the open library. Finish compiling first. Starting a worker requires at least 12 GiB available physical memory and 16 GiB commit headroom. Name search remains available if resources are busy.

Only single foreground CPU requests use this permission. Existing client and asset grants still apply. No project data is read. This choice does not authorize deep review, GPU inference, a model change or background indexing alongside UE. Revoke the permission from the same panel. Review again after changing components or closing the library.

## UE native packages and batch return

- This build was tested with UE 5.9.0 CL 61469031. Keep standalone static mesh, Material and Texture2D .uasset files under their original Content-relative paths. Select the static meshes and send to a connected project. Verified dependencies are included by default. Opt into a whole group before review if needed. Check every mesh, module and mount. The editor refuses incomplete, conflicting or edited targets.
- Confirm in the editor, reopen the project and verify saved.json for the original operation. In SceneTrove select every mesh entry in that operation and review the adjacent reopened.json. Counts include dependencies.
- Select saved meshes in the Content Browser, right-click **Add to SceneTrove** and check dependencies, size and permission to copy. Collect the indicated Content folder in SceneTrove. A renamed managed copy preserves the Content layer. Keep linked sources available. See the [UE project guide](UE.md).

## Leaving SceneTrove and recovering work

Open Sources & tasks to review pending work. Economy, Balanced and Performance change only the gap between batches of scanning, analysis and preview generation. Balanced is the default. The preview memory limit is 32, 80 or 128 MiB, with 80 MiB as the default. Usage is a pixel estimate. Currently displayed images may occupy additional memory. Freeing idle previews leaves originals, disk caches, indexes and manual covers intact. Both settings apply to this open library session.

Pause background work to retain scan progress at a batch boundary and request a pause of current indexing. You can also pause indexing on its own. Check sources before resuming. Review failed or cancelled work and changed sources separately.

- Minimize keeps a taskbar button. More → Hide in tray keeps active grants and tasks running. In the tray open SceneTrove, view progress, pause, resume or request exit.
- Close exits directly when there is no pending work. Otherwise check the listed tasks and recovery details. Cancel or dismiss the prompt to keep working. Keep running hides the window in the tray. Quit SceneTrove stops new requests, waits for safe completion and releases the library.
- On reopening check Sources & tasks or Offline models. Reconcile uncertain file and project operations before sending again.


## Search in SceneTrove and select in Unreal Editor

1. Build the UE 5.9.0 Win64 SceneTroveBridge source and enable it in a separate test project. Back up first. Keep existing plug-ins intact.
2. Create a test library, link the project or its Content directory, then scan it. Name search works without models. Semantic search needs a compatible local index. Start deep search explicitly.
3. Run `SceneTrove.Connect` in the editor console and approve a private exchange folder outside the project. Choose that same folder under UE → Connect UE exchange folder in SceneTrove. Connecting grants no new source access.
4. Choose a project in the UE menu. Use the short session identifier for duplicate names. Only scanned, available assets from linked sources are eligible. Empty results stay in scope. Choose All linked sources to reset.
5. Select 1–24 saved assets from one project and click → UE or press Alt+B. Check the selection in the Content Browser. Navigation imports nothing and does not save the project. Supported files include .uasset and .umap in project Content or mounted project plug-in Content. Unregistered files, redirectors and ambiguous packages cannot be selected.
6. Right-click one asset in the Content Browser and choose Show in SceneTrove or Show pack in SceneTrove. Rescan after renaming, moving or replacing files. End the session with `SceneTrove.Disconnect` or stop navigation in SceneTrove.

**Test coverage**  Isolated UE 5.9 projects verified plug-in loading, asset registration and selection readback. Automated integration used a test module and a message relay. Direct interaction between unmodified apps, menu clicks, window focus and two visible editors still need interactive verification.

## Business tools and project scope

The server defines 24 tools. Refresh `tools/list` after changing grants. Consult the returned action schemas for member limits and option names. Each operation checks the client, library, packs and revisions.

| Tool | Purpose |
|---|---|
| `studio_query` | Read business data and job state |
| `studio_edit` | Run authorized edits and organization actions |
| `studio_view` | Use approved preview and inspection capabilities |
| `studio_manage` | Management actions with additional full-scope requirements |
| `workspace_request` | Submit with request and check status using the same request_id. The owner handles permissions and high-risk decisions |
| `studio_ue` | Separately granted project scope and bidirectional navigation. Routine approved navigation runs directly |

Connect the project in the desktop first. Grant UE navigation only to trusted clients. Call `studio_ue` with action `ue_projects`. Use a returned `project_id` with `query` in `search_assets`, including on subsequent pages. Only the intersection of approved packs and that live project is searchable. Do not combine with across or pass filesystem paths.

Use `ue_locate` to select 1–24 results in a single project, `ue_show` to reveal one asset in SceneTrove or `ue_pack` for its pack. Each takes `options.id` set to the project reference, `members` containing asset_id and revision pairs, and a new 32-character lowercase hexadecimal `request_id`. Retry an identical call with the original request ID. Get fresh handles and cursors after reconnecting.
