[Home](README.en.md) · [Product guide](PRODUCT.en.md) · [Quick start](PRODUCT.en.md#start) · [Compatibility](guide/Compatibility.md) · [简体中文](CAPABILITIES.md)

**1.1.0-beta.1 · Unsigned prerelease**  Search a connected UE project, press Alt+B to select saved assets and navigate back to an asset or pack. This beta adds local pack detection rules, granular MCP grants and project-scoped search. Use a fresh directory and test library. Keep the stable build and independent backups.

<a name="contents"></a>

# SceneTrove feature guide

Windows 1.1.0-beta.1 Release. Choose an area to find the operation, command and requirements. Feature names link to the public implementation.

[Library](#library) · [Asset packs](#packs) · [Metadata](#records) · [Filters](#filters) · [Smart search](#search) · [Cross-library selection](#selection) · [Textures](#images) · [3D inspection](#models) · [Dependencies](#relations) · [Validation](#checks) · [File delivery](#files) · [Project delivery](#projects) · [Editor plug-ins](#plugins) · [Local models](#local-ai) · [AI assistants](#mcp) · [Recovery](#recovery) · [Desktop](#desktop)

<a name="library"></a>

## Library

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Create and reopen](desktop/Avalonia/LibraryWindow.axaml.cs)** | Create a library in its own folder, reopen an existing one and recall its location. Each library has a single writer. | Startup › New or open library |
| **[Link in place](desktop/Avalonia/LibraryDialogs.cs)** | Keep originals where they are. Discover packs, build previews and search registered items while scanning continues. | Link folder |
| **[Folder and ZIP intake](desktop/Avalonia/FileDialogs.cs)** | Pick or drop files, folders or ZIPs. Check size, free space, identical content, conflicts and skips. Rename the destination and verify each copy before registration. | Collect files or folders · Ctrl+O |
| **[Gallery and folders](desktop/Avalonia/StudioWindow.axaml.cs)** | Browse packs, source folders, all items, favorites and supporting project files. Go forward or back, refresh and resize thumbnails. | Sidebar · F5 |
| **[Selection and details](desktop/Avalonia/StudioWindow.axaml.cs)** | Click to select, double-click or press Enter for details. Use arrows, Ctrl, Shift or multi-select. Select all loaded items or clear the selection. | Gallery › Details |
| **[Originals and clipboard](desktop/Avalonia/DesktopExchange.cs)** | Reveal a file, choose an application or use the default viewer. Drag or copy originals, or copy just a name, path, preview or technical JSON. | More › Open and copy · Ctrl+C |
| **[Source availability](desktop/Avalonia/LibraryDialogs.cs)** | Rescan, pause, resume and opt into change detection. Search approved offline records, view cached thumbnails and edit tags. Verify the original media before retrieval. | Sources and tasks |
| **[Unlink and restore](desktop/Avalonia/LibraryDialogs.cs)** | Revoke offline access or unlink a folder. Review affected files, favorites and plans before removing or restoring a source registration. Keep originals and selections. | Sources and tasks / Library exchange |

[Contents](#contents)

<a name="packs"></a>

## Asset packs

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Source packs](desktop/Avalonia/LibraryDialogs.cs)** | Group automatically or as one pack. Rename, split, merge, hide or show packs, exclude or restore subfolders and pause updates for a pack. | Manage packs |
| **[Primary membership](desktop/Avalonia/ProductDialogs.cs)** | Create fixed or folder-based packs, assign items, merge or dissolve packs, leave items loose, return to folder rules and undo changes. | Product packs |
| **[Shared metadata](desktop/Avalonia/ProductDialogs.cs)** | Share product, author, vendor, URL, acquisition date, license notes, tags and descriptions. Override tags and hide shared descriptions per item. | Product packs |

[Contents](#contents)

<a name="records"></a>

## Metadata

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Asset records](desktop/Avalonia/OrganizationDialogs.cs)** | Edit display names, categories, descriptions, nested tags, aliases, ratings, colors and notes. Mark whole objects, parts, groups or unknown composition. | Organize / Notes |
| **[Custom fields](desktop/Avalonia/OrganizationDialogs.cs)** | Create, change or remove text, enum and numeric fields with units or allowed values. | Organize › Custom fields |
| **[Batch editing](desktop/Avalonia/OrganizationDialogs.cs)** | Edit up to 128 items per batch in one library. Preview differences, preserve unspecified fields, check revisions and undo the last batch. | More › Organize |
| **[Vocabulary](desktop/Avalonia/TermDialogs.cs)** | Sort by usage, path or recent edits. Find aliases, color tags, rename, move or merge branches, inspect impact, undo and exchange JSON vocabularies. | Categories and tags |
| **[CSV and JSON](desktop/Avalonia/SheetDialogs.cs)** | Export records, map or skip columns and clear selected fields explicitly. Check IDs and revisions or match external rows to a unique original name in the selection. | Metadata exchange |
| **[Sources and rights](desktop/Avalonia/RightsDialogs.cs)** | Record purchase history, author, license version and evidence. Track project use, copying or repair, and redistribution separately. Records confer no rights. | Details › Source and license |

[Contents](#contents)

<a name="filters"></a>

## Filters

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Names and paths](desktop/Avalonia/StudioWindow.axaml.cs)** | Match original or display names, relative paths, tags, aliases, primary category and descriptions. Check why an item matched, cancel or reset without AI. | Search · Ctrl+F |
| **[Asset types](desktop/Avalonia/StudioWindow.axaml.cs)** | Distinguish static meshes, composite blueprints, models and standalone images. Exclude separate parts or limit a query to one pack. | Filters / Advanced filters |
| **[Color and format](desktop/Avalonia/AttributeFilters.cs)** | Inspect available attributes, units and missing values. Filter by format and dominant color from visible pixels or verified base-color maps, separately from manual labels. | Color and format |
| **[Measurements](desktop/Avalonia/CollectionDialogs.cs)** | Test width, depth and height separately. Convert mm, cm, m, in and ft. Filter by triangles, slots, broken references or custom numbers. Flag missing readings. | Advanced filters |
| **[Combined conditions](desktop/Avalonia/CollectionDialogs.cs)** | Match all or any, or exclude conditions. Filter by category branch, notes, favorites, rating, recorded rights, composition and custom text. | Advanced filters › Add condition |
| **[Smart collections](desktop/Avalonia/CollectionDialogs.cs)** | Save filters and reevaluate with current access. Distinguish matches, items needing review, alternatives and exclusions. Remove a definition independently. | Smart collections |

[Contents](#contents)

<a name="search"></a>

## Smart search

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Image and text](desktop/Avalonia/LibraryDialogs.cs)** · Local model | Search with English or Chinese text, a PNG or JPEG up to 8 MiB and 2048 pixels per side, or both. Pick, drop or paste a reference without importing it. Find similar items from details. | Smart › Image · Ctrl+Shift+V |
| **[View evidence and result groups](desktop/Presentation/Smart.cs)** · Local model | Separate exact matches, alternatives, related items and uncertain results. Inspect the matching view or source preview. Expand without rerunning inference. Empty results are valid. | Results › Show suggestions |
| **[Deep review](desktop/Avalonia/StudioWindow.axaml.cs)** · Local model | Request one deeper search, add an exclusion description and inspect the evidence. Return to prior smart results while the query, access and index are valid. | Search mode › Deep |

Smart search requires verified local components and a compatible index. Weights and Python are not bundled.

[Contents](#contents)

<a name="selection"></a>

## Cross-library selection

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Multiple libraries](desktop/Avalonia/ExchangeSearchScope.cs)** | Add up to eight closed libraries and optionally include the current one. Approve packs separately, merge and page read-only results, revoke individual grants or close the window. | Library exchange › Search |
| **[Duplicate references](desktop/Avalonia/ExchangeSearchResults.cs)** | Keep namesakes distinct with source paths. Collapse or expand references to the same physical original. Semantic searches need compatible indexes. Name mode remains available. | Cross-library search |
| **[Favorites and basket](desktop/Avalonia/ExchangeBasket.cs)** | Star items, collect picks from authorized libraries, remove several members or clear only visible items. Undo supported changes. | Basket · Ctrl+B / Ctrl+Z |
| **[Fixed collections](desktop/Avalonia/ExchangeBasket.cs)** | Save basket items as a fixed set. External references retain library, asset and revision IDs. Recheck after reconnecting without silently upgrading to a new revision. | Cross-library search › Basket |
| **[Side-by-side review](desktop/Avalonia/SelectionDialogs.cs)** | Compare dimensions, triangle counts and material slots for two to four assets. Missing values remain unknown. | Select multiple › Compare |
| **[Scene plans](desktop/Avalonia/SelectionDialogs.cs)** | Save picks, alternatives, notes and reasons for a scene. Reopen, edit decisions and check stale references. | Save plan / Scene plans |

[Contents](#contents)

<a name="images"></a>

## Textures

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Image records](desktop/Avalonia/TextureWindow.axaml.cs)** | View originals and previews, pixel dimensions, bit depth, alpha and color information. Coverage includes common PNG, JPEG, TGA, Radiance HDR and selected scanline EXR files. | Details / Texture inspector |
| **[Channels and sampling](desktop/Avalonia/TextureWindow.axaml.cs)** | Isolate RGBA channels, sample source pixels and switch color interpretation. Display exposure adjustments on floating-point images leave measurements intact. | Texture inspector › Channels |
| **[Tiling and material sphere](desktop/Avalonia/TextureWindow.axaml.cs)** | Tile maps on a plane, check seams and preview on a sphere. Inspect tangent normals, flip green and split ORM into occlusion, roughness and metalness. | Texture inspector › Projection |

[Contents](#contents)

<a name="models"></a>

## 3D inspection

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Static models](desktop/Avalonia/ViewerWindow.axaml.cs)** | Orbit, pan, zoom, reset and select front, back or top views. Static OBJ, glTF, GLB and selected FBX 7.x inputs. Fall back to a still preview when needed. | Details › View in 3D |
| **[Surface and geometry](desktop/Avalonia/ViewerWindow.axaml.cs)** | Switch between material, clay, wireframe, face normals and UV checker. Inspect dimensions, units, triangles, unique vertex positions, slots and external maps. | 3D view · Keys 1–5 |
| **[Lighting and slots](desktop/Avalonia/ViewerWindow.axaml.cs)** | Isolate material slots. Switch between studio, daylight and dusk lighting. Eligible opaque glTF and GLB models can use the PBR viewport. | 3D view › Lighting |
| **[Custom covers](desktop/Avalonia/ViewerWindow.axaml.cs)** | Save the current view to the gallery or restore the default. A custom cover does not replace search views. | 3D view › Save cover |

[Contents](#contents)

<a name="relations"></a>

## Dependencies

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Identity and variants](desktop/Avalonia/RelationVersions.cs)** | Confirm the same object, an alternate format, another version or a derivative. Collapse matching representations, set a preference, dismiss suggestions, unlink or undo. | Dependencies › Compare versions |
| **[Dependency graph](desktop/Avalonia/RelationGraph.cs)** | Navigate direct and indirect references in either direction. Find shared, missing, offline and cyclic links. Trace a texture back to its known users. | Dependencies › Graph |
| **[Broken links](desktop/Avalonia/RelationRepairs.cs)** | Select candidates, resolve ambiguous names and review rights and output. Create separate repair copies for eligible OBJ or external glTF references. Originals stay unchanged. | Dependencies › Repair |
| **[Repair copies](desktop/Avalonia/RelationRepairs.cs)** | Review receipts for the current revision, reconcile interrupted operations and move eligible copies to holding or restore them. | Dependencies › Copies |
| **[Revision comparison](desktop/Avalonia/RelationVersions.cs)** | Find versions by name or relative path. Compare file format, dimensions, materials, digest, size, maps and dependencies. Detect dependency changes even when the main file matches. | Versions and comparison |
| **[Where used](desktop/Avalonia/RelationVersions.cs)** | Find saved picks and alternatives, and review the last confirmed project usage records. | Versions › Known uses |

[Contents](#contents)

<a name="checks"></a>

## Validation

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Check a selection](desktop/Avalonia/EvidenceDialogs.cs)** | Check whole objects, size, triangles, slots, dependencies and rights. Separate matches, unknowns, alternatives, exclusions and stale references. Review visual exclusions manually. | More › Check selection |
| **[Rule presets](desktop/Avalonia/QualityDialogs.cs)** | Create, copy, edit, import, export, enable, disable and remove data-only rules. Set a default, units, inclusive bounds and required fields. Import JSON or .stcheck. | Custom checks / Review quality |
| **[Validation reports](desktop/Avalonia/QualityDialogs.cs)** | Inspect readings, ranges and status for one asset or preview and export batch reports as JSON. Flag missing readings. | Review quality / Batch checks |

[Contents](#contents)

<a name="files"></a>

## File delivery

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[File export](desktop/Avalonia/FileDialogs.cs)** | Export originals or include approved dependencies. Check destination, name conflicts, disk space and rights before writing and verifying a new folder. | Export · Ctrl+E |
| **[Transfer history](desktop/Avalonia/FileDialogs.cs)** | Distinguish verified, pending and incomplete batches. Recheck copies and resume eligible registration without duplicating transfers. | File history and recovery |
| **[Asset archives](desktop/Avalonia/ExchangeDialogs.cs)** | Archive selected files and dependencies with a manifest. Restore to a fresh directory without automatic linking or permission grants. | Library exchange › Archive |

[Contents](#contents)

<a name="projects"></a>

## Project delivery

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Project preflight](desktop/Avalonia/ProjectDialogs.cs)** | Set a simulated target, version, folder and mounts. Check dependencies, rights, conflicts and default rules. Review proposed additions, reuse, blockers and plan JSON. | Project delivery › Offline review |
| **[Simulation](desktop/Avalonia/ProjectHistory.cs)** · Simulation | Rehearse delivery, examine history, reconcile by operation and preview withdrawal and return sets. Writes simulation records only. | Simulation history |
| **[Targeted transfers](desktop/Avalonia/ConnectedProjects.cs)** · Plug-in | Prepare an archive or verify a project directory and connection code. Send a reviewed file list, reconcile after disconnects and confirm import in the host. | Send to connected project |
| **[Reopen receipts](desktop/Avalonia/HostDialogs.cs)** · Plug-in | Reopen the saved project, validate receipts for the original operation and record additions, reuse and usage history. Reconcile interrupted steps by operation ID. | Project delivery › Reopen receipts |

An offline plan does not establish a successful host import.

Install the matching integration separately. The host requires confirmation after transfer.

[Contents](#contents)

<a name="plugins"></a>

## Editor plug-ins

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[UE static assets](integrations/UnrealEngine/SceneTroveBridge/Source/SceneTroveBridge/Private/SceneTroveBridge.cpp)** · Unreal | Receive a single-slot static FBX and PNG, save mesh, material and texture, locate in Content Browser, reopen, verify and return the selected mesh with files. | UE 5.9.0 · Receive / Verify / Return |
| **[UE native packages](integrations/UnrealEngine/SceneTroveBridge/Source/SceneTroveBridge/Private/NativePackages.h)** · Unreal | Transfer supported static meshes, materials and Texture2D dependencies or the source group. Preserve mounts, check conflicts and reuse, and return selected meshes in batches. | Unreal Content Browser |
| **[Blender round trips](integrations/Blender/scenetrove_bridge/__init__.py)** · Blender | Receive a static single-mesh GLB or PNG, save asset data blocks, reopen, verify, locate, reuse and return selections. Withdraw only untouched, unreferenced additions from this batch. | Blender 5.2.3 LTS add-on |

Verified scope only on UE 5.9.0 CL 61469031 for Win64. Build the plug-in locally. No general project rollback.

Windows Blender 5.2.3 LTS on isolated test files. Background checks only. Interactive menus and other versions remain unverified.

[Contents](#contents)

<a name="local-ai"></a>

## Local models

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Local components](desktop/Avalonia/ModelDialogs.cs)** · Local model | Check compatible .stpack or .stmodel files and matching weight directories. Reuse installed components read-only and enable or disable them. Search needs the complete EmbeddingGemma 2 component. | Offline models |
| **[Index maintenance](desktop/Avalonia/ModelDialogs.cs)** · Local model | Choose a profile, start or resume indexing and opt into incremental updates. Inspect coverage and progress, pause, cancel, retry or resume verified checkpoints. | Offline models / Tasks |
| **[Index generations](desktop/Avalonia/ModelDialogs.cs)** · Local model | Check inputs and permissions before switching. Roll back to a verifiable previous model and index. Keep embedding spaces separate, retaining indexes and edits when disabled. | Offline models › Current and previous |
| **[Foreground CPU queries](desktop/Avalonia/ModelDialogs.cs)** · Local model | Start inference on demand and release idle workers. Grant revocable foreground search for this session with one idle UE editor. Use name search when resources are low. | Offline models › Allow CPU lookup |
| **[Saved AI proposals](desktop/Avalonia/OrganizationDialogs.cs)** · Limited | Accept, reject or defer previous title, description and tag suggestions. New caption generation and GPU indexing are disabled in this build. | Organize › AI suggestions |

Smart search requires verified local components and a compatible index. Weights and Python are not bundled.

Existing proposals only. Caption inference and GPU indexing are disabled in this release.

[Contents](#contents)

<a name="mcp"></a>

## AI assistants

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Pairing and presets](desktop/Avalonia/AccessDialogs.cs)** · MCP | Off by default. Match a code, select packs and choose read-only, organization, delivery, full or custom permissions. Revoke one or all connections. | AI access › Connections |
| **[Discovery and previews](desktop/Mcp/ToolCatalog.cs)** · MCP | Discover available tools. Page through packs, assets, match evidence, dependencies and verified usage records. Grant thumbnails and matched views separately. | AI access › Scope |
| **[Approved images and two-library search](desktop/Avalonia/AccessDialogs.cs)** · MCP | Approve a reference, deep search or a second library separately. Read-only comparison is scoped to approved packs, independently of desktop grants. | AI access › Reference / Compare |
| **[Organization and selection](desktop/Avalonia/AccessDialogs.cs)** · MCP | Permit display names, tags, pack management, relationship decisions, basket edits and saving collections. Preview plans, check request status and undo supported changes. | AI access › Custom permissions |
| **[Original access](desktop/Avalonia/AccessDialogs.cs)** · MCP | Grant the path or contents of a selected revision separately. A preview grant excludes originals. Revocation cannot withdraw data already shared. | AI access › Single approval |
| **[Delegation and retry](desktop/Mcp/ToolCatalog.cs)** · MCP | Approve specific sheet, vocabulary, report, diagnostic, backup, migration or delivery plans. Index tasks require all packs. Recheck identity after reconnection and reconcile prior requests. Clients cannot self-authorize or confirm host imports. | AI access / Task approvals |

Off by default. Desktop approval is required. An external client may forward approved data.

[Contents](#contents)

<a name="recovery"></a>

## Recovery

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Manual and daily backups](desktop/Avalonia/LibraryDialogs.cs)** | Back up locally or to another location. Run daily backups after the first change, retain 1–90 copies or turn them off. Snapshots omit original media. | Back up library |
| **[Upgrade and migration](desktop/Avalonia/MigrationDialogs.cs)** | Verify a snapshot before upgrading formats 1–3 to format 4. Migrate a beta.15 library or backup to a new folder and review omissions, rights and sources. | Startup › Migrate or restore |
| **[Library ZIP](desktop/Avalonia/ExchangeDialogs.cs)** | Package a full catalog snapshot and selected files. Check omitted items and SHA-256. ZIPs are unencrypted. Keep unselected originals separately. | Library exchange › Migration ZIP |
| **[Independent recovery](desktop/Avalonia/MigrationDialogs.cs)** | Restore a snapshot or migration ZIP to a new location. Verify it, approve sources again and rebuild indexes. Roll back with the matching program and pre-upgrade snapshot. | Startup › Migrate or restore |

[Contents](#contents)

<a name="desktop"></a>

## Desktop

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **[Background tasks](desktop/Avalonia/TaskControls.cs)** | Check running, queued, paused or failed work. Pause background work or just indexing. Resume scans, retry indexes and cancel eligible tasks. | Sources and tasks |
| **[Resources and exit](desktop/Avalonia/TaskControls.cs)** | Set scan pacing and preview cache limits. Release idle previews. Use the tray to check progress, pause or resume, and review pending work before exiting. | Tasks / System tray |
| **[Integrity and diagnostics](desktop/Avalonia/VersionDialogs.cs)** | Inspect version, runtime, locations and catalog format. Verify application and guide files, preview diagnostics and save them locally. | Version and recovery |
| **[Language and keyboard](desktop/Avalonia/StudioWindow.axaml.cs)** | Switch between Chinese and English. View shortcut help, navigate by keyboard, refresh, go back or dismiss notices. | Language / Shortcut help |

[Contents](#contents)
