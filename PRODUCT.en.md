[Home](README.en.md) · [Feature index](CAPABILITIES.en.md) · [简体中文](PRODUCT.md)

**1.1.0-beta.1 · Unsigned prerelease**  Search a connected UE project, press Alt+B to select saved assets and navigate back to an asset or pack. This beta adds local pack detection rules, granular MCP grants and project-scoped search. Use a fresh directory and test library. Keep the stable build and independent backups.

# SceneTrove product guide

[Get started](#start) · [Capabilities](#features) · [Examples](#why) · [AI access](#agent) · [Editors and plug-ins](#bridge) · [Architecture and source](#architecture)

**Start with a fresh SceneTrove library.** [Switching versions and backups](guide/Changes.md)

<a name="start"></a>

## Try it with one small folder

1. [Download the portable ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTrovePortable.zip), [check its SHA-256](guide/Acceptance.md), extract the entire archive into a new folder and run `App\SceneTrove.Avalonia.exe`.
2. Create a library in an empty folder. Link a small folder of assets you’ve backed up.
3. Press <kbd>Ctrl</kbd> + <kbd>F</kbd> to search. Double-click to inspect. Press <kbd>Ctrl</kbd> + <kbd>B</kbd> to add a pick to the basket. Check dependencies and export to a fresh folder.

> **Unsigned release.** Windows may flag an unknown publisher. Checksums verify contents only. Keep system protections enabled and stop if Windows blocks the app or the source is uncertain. Installation, upgrades, repair and removal have yet to be tested on a clean system.

[Quick start](QUICKSTART.md) · [User guide](guide/Guide.en.md) · [FAQ](FAQ.md) · [Backup and recovery](guide/Recovery.md) · [Changes](guide/Changes.md) · [Privacy](guide/Privacy.md)

<a name="features"></a>

## What can SceneTrove do?

| Area | Key features | In practice |
| :--- | :--- | :--- |
| **[Library](CAPABILITIES.en.md#library)** | Link folders, collect files and ZIPs, browse offline | Keep files in place. When a drive is offline, review cached previews and edit tags for authorized assets. |
| **[Asset packs](CAPABILITIES.en.md#packs)** | Group by folder or selection, split and merge packs | Share credits, sources and tags across a pack. Override individual items without moving files. |
| **[Metadata](CAPABILITIES.en.md#records)** | Nested tags, aliases, ratings, custom fields and rights | Exchange CSV or JSON records. Preview changes before applying them and undo a batch. |
| **[Filters](CAPABILITIES.en.md#filters)** | Names, paths, dominant color, format, size and smart collections | Filter out parts and set separate width, depth and height limits. Review missing measurements separately. |
| **[Smart search¹](CAPABILITIES.en.md#search)** | English and Chinese text, reference images, combined queries and multiple views | Add a description to a picture and check which view matched. Start a deeper search on request. |
| **[Cross-library selection](CAPABILITIES.en.md#selection)** | Search multiple libraries, collect picks and save scene plans | Include up to eight other libraries. Compare two to four assets and keep revisions, alternatives and notes. |
| **[Textures](CAPABILITIES.en.md#images)** | Sample RGBA, adjust exposure, tile textures and preview on a sphere | Inspect seams, normals and ORM channels. Preview common HDR and selected EXR files. |
| **[3D inspection](CAPABILITIES.en.md#models)** | Material, clay, wireframe, face normals and UV checker | Check geometry and individual material slots. Preview supported static glTF and GLB assets in PBR. |
| **[Dependencies](CAPABILITIES.en.md#relations)** | Group formats, trace uses, compare revisions and repair links | Find the models that share a map. Save repaired copies of eligible OBJ and external glTF files. |
| **[Validation](CAPABILITIES.en.md#checks)** | Check a selection, save rules and export reports | Reuse size and triangle limits across batches. Check missing files and recorded rights. |
| **[File delivery](CAPABILITIES.en.md#files)** | Retrieve originals, include dependencies and restore archives | Check conflicts, space and copying rights. Reconcile interrupted deliveries before retrying. |
| **[Project delivery](CAPABILITIES.en.md#projects)** | Preflight, simulate, send to a specific project and verify receipts | See proposed additions, reuse and blockers. Confirm import in the editor and verify after reopening. |
| **[Editor plug-ins²](CAPABILITIES.en.md#plugins)** | Unreal Engine 5.9.0 and Blender 5.2.3 LTS | Transfer native UE dependencies and return meshes in batches. Blender accepts static single-mesh GLB or PNG. |
| **[Local models¹](CAPABILITIES.en.md#local-ai)** | Reuse components, resume indexing, update incrementally and roll back | Retain a valid prior index. Allow foreground CPU search for one session with a single idle UE editor. |
| **[AI assistants](CAPABILITIES.en.md#mcp)** | MCP pairing, restricted access, two-library search and delegated tasks | Grant search and selection separately from access to files and paths. Revoke individual connections. |
| **[Recovery](CAPABILITIES.en.md#recovery)** | Daily backups, upgrades, migration ZIPs and independent restores | Move a full catalog snapshot with selected files. See which originals still need a separate copy. |
| **[Desktop](CAPABILITIES.en.md#desktop)** | Two interface languages, shortcuts, tray, cache and diagnostics | Pause indexing while scanning continues. Review unfinished work before quitting. |

¹ Smart search requires [local components and compatible indexes](guide/Notices/Consent.md). Organize, search by name, inspect and retrieve originals without AI.<br>
² Download plug-ins separately. Check the [tested host versions and inputs](guide/Compatibility.md).

**[Explore all 77 groups of operations, requirements and source links](CAPABILITIES.en.md)**

<a name="why"></a>

## SceneTrove in practice

### Keep the folders you’ve built over the years

Start by linking an existing folder. Group an FBX, a GLB and a render of the same piece of furniture into one gallery item. Choose the exact file at export. When you change computers, the [migration manifest](guide/Recovery.md) tells you which originals still need a separate copy.

### Find the look, then check the fit

You have **70 cm** of wall space. Search with a reference image and “green backrest, wooden arms,” then set the maximum width to 700 mm. The model below measures 641 mm across, leaving **59 mm** to spare. Models with missing dimensions or units stay separate for review.

![The 3D inspector showing the lounge chair and its dimensions of 641 × 681 × 914 mm](media/model-zh.png)

<kbd>1</kbd> Material　 <kbd>2</kbd> Clay　 <kbd>3</kbd> Wireframe　 <kbd>4</kbd> Face normals　 <kbd>5</kbd> UV checker

### See what shares a texture before you change it

Suppose the chair, desk and cabinet all use the same oak finish. Follow a mesh to its material and maps, then trace a texture back to its known users. Check whether dependencies changed even when the main file stayed the same.

![Example dependency graph. Three pieces of furniture share a material and a wood map. Trace the map back to its users.](media/guide/links-en.svg)

### Remember which revision you chose and why

Collect props from several libraries in one basket. A fixed collection pins the revisions you chose. A scene plan records alternatives and reasons. Reopen it six months later and check which references have changed. To keep the actual files, [archive the selection](CAPABILITIES.en.md#files).

<details>
<summary>See the texture inspector and selection basket</summary>

[![Texture inspector with channel controls, tiling and a material sphere](media/image-en.png)](media/image-en.png)

![A basket of six props with options to inspect, save the selection and export](media/basket-zh.png)

</details>

<a name="agent"></a>

### Delegate the shortlist and keep control of your files

Ask an assistant to find chairs up to 70 cm wide in two furniture packs and put the candidates in your basket. Grant just those actions while keeping file contents and real paths private. MCP is off by default, and you can revoke each connection independently.

<details>
<summary>See a sample tool call and permission boundaries</summary>

After desktop pairing, a client can pass these arguments to `search_assets`. This example uses name search and a width in millimeters. It needs no local AI model.

```json
{
  "query": "chair",
  "mode": "name",
  "kind": "model",
  "max_width_mm": 700,
  "limit": 8
}
```

Approve connections in the desktop app. File paths, original contents and write operations require separate grants. Revocation stops future access but cannot recall data already shared. External clients may forward content to other services.

[Pairing, permissions and revocation](guide/MCP.md) · [Privacy](guide/Privacy.md)

</details>

<a name="bridge"></a>

## From library to editor and back

Plain file export needs no plug-in. For an editor round trip, check dependencies, rights and conflicts before sending to the chosen project. Confirm import in the editor, save and reopen to verify what arrived and what was reused. Return selected assets to SceneTrove for your next project.

![Workflow diagram. Check a selection, deliver to Unreal or Blender, reopen and verify, then return selected assets.](media/guide/bridge-en.svg)

- **Unreal Engine 5.9.0**　[Plug-in source ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveBridge-UE5.9-Source.zip) · [Build guide](guide/UE.md). Requires the matching engine and C++ toolchain. Tested with single-slot static FBX, PNG and a specific group of native asset dependencies.
- **Blender 5.2.3 LTS**　[Add-on ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveBlender.zip) · [Setup guide](guide/Blender.md). Start with a self-contained static single-mesh GLB or PNG. Testing focused on background data operations.

<a name="architecture"></a>

## Open source and architecture

SceneTrove is free to use without a subscription or vendor account. The desktop, MCP server, readers, local inference adapter and original UE plug-in code are available for commercial use under [Apache-2.0](LICENSE). The Blender add-on uses [GPL-3.0-or-later](integrations/Blender/scenetrove_bridge/COPYING). [Branding and artwork](guide/Notices/Brand.md), third-party components and assets have [separate terms](TERMS.md).

**Two entry points share one C# core.** SceneTrove is a modular monolith built on .NET 10. The Avalonia desktop and MCP share authorization, validation, tasks, receipts and undo rules. Each library has a single writer. Local inference runs on demand without direct write access to libraries or projects.

![Architecture diagram. Desktop and MCP share five business domains, with isolated scene reading and optional local inference.](media/guide/core-en.svg)

<details>
<summary>Browse the source and component notes</summary>

- **Each library owns its data.** Every library has its own [SQLite store](desktop/Adapters/Storage/CatalogStore.cs) with a single writer. Cross-library queries require explicit access. Each library can be [backed up and restored](desktop/StudioHost/LibraryBackup.cs) independently.
- **Readers have boundaries.** A separate process parses static scenes with SharpGLTF and Prowl.Clay. When a model asks for another file, the [companion file reader](desktop/Adapters/Formats/CompanionReads.cs) checks the request first.
- **AI is optional by design.** The [local inference worker](desktop/Adapters/ModelServices/ModelWorker.cs) runs on demand without direct write access to a library or project. Disabling it preserves your index and manual edits.

| Follow a question into the code | Start here |
| --- | --- |
| How does the desktop manage data? | [C# / .NET 10 and Avalonia](desktop/Avalonia/StudioWindow.axaml) · [SQLite storage](desktop/Storage/Storage.csproj) · [Business modules](desktop/Modules/Modules.csproj) |
| How does a mesh reach the viewport? | [Isolated scene reader](desktop/SceneWorker/Program.cs) · [Format adapters](desktop/Adapters/Formats/FormatInspector.cs) · [Material viewport](desktop/Avalonia/MaterialViewport.cs) |
| What can an assistant access? | [MCP server](desktop/Mcp/ToolCatalog.cs) · [Local search](desktop/Modules/Search/Application/VectorSearch.cs) · [Optional Python encoder](tools/native_encoder.py) |
| How do editors receive assets? | [UE project plug-in](integrations/UnrealEngine/SceneTroveBridge/README.md) · [Blender add-on](integrations/Blender/scenetrove_bridge/__init__.py) |

[Complete source ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTrove-1.1.0-beta.1-Source.zip) · [Build instructions](BUILD.md) · [Dependencies](DEPENDENCIES.md) · [Verification script](verify_release.py) · [Redistribution terms](TERMS.md)

</details>

### Help shape SceneTrove

**1.1.0-beta.1 is in release.** Find, inspect and export an asset from a pack you know well. Where did SceneTrove save time? Where did you still reach for File Explorer? Share your experience with private paths and proprietary content removed.

[Report a search mismatch](https://github.com/sheeepa/SceneTrove/issues/new?template=02-search.md) · [Report a bug or suggest a feature](https://github.com/sheeepa/SceneTrove/issues/new/choose) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md)
