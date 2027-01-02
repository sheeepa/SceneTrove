<h1 align="center">SceneTrove 拾景</h1>

<p align="center"><strong>Next-Generation Open-Source Digital Asset Management</strong></p>

<p align="center">
  <a href="https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTrovePortable.zip"><strong>Download portable ZIP</strong></a> · <a href="https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveSetup.exe">Windows installer</a> · <a href="PRODUCT.en.md#start">Quick start</a> · <a href="README.md">简体中文</a><br>
  <sub>Windows 11 x64 · 1.1.0-beta.1 (unsigned) · Free to use, no account required</sub>
</p>

**1.1.0-beta.1 · Unsigned prerelease**  Search a connected UE project, press Alt+B to select saved assets and navigate back to an asset or pack. This beta adds local pack detection rules, granular MCP grants and project-scoped search. Use a fresh directory and test library. Keep the stable build and independent backups. [UE navigation](docs/en/unreal.md) · [MCP tools](docs/en/tools.md)


![SceneTrove desktop interface with the asset library, search controls and asset details](media/gallery-en.png)

<p align="center"><a href="#library">Comprehensive</a>　/　<a href="#inspect">Powerful</a>　/　<a href="#search">Advanced</a>　/　<a href="#design">Modern</a>　/　<a href="#open">Open source</a></p>

**1.0 is the starting point.** Our goal is to keep SceneTrove comprehensive, powerful, advanced, modern and open source. We will keep improving it alongside the people who use it.

<a href="docs/en/index.md">Full English handbook</a> · <a href="docs/zh/index.md">中文手册</a>

<a name="library"></a>

## Comprehensive

### Support for the entire digital asset lifecycle

SceneTrove brings collection, organization, search, inspection, selection, delivery and maintenance into one workspace.

Artists and production teams can manage visual references, images, PBR textures, 3D models and supported native Unreal Engine assets across multiple libraries and folders while preserving their existing file structure.

- **Multiple asset types** Organize images, textures, models and supported project resources in a shared catalog.
- **Multiple libraries and sources** Manage assets across storage locations and search and select across authorized libraries.
- **Flexible organization** Combine categories, tags, aliases, attributes, favorites, collections and asset packs with batch editing.
- **End-to-end workflows** Manage assets from initial collection and review through delivery, backup and recovery.
- **Creative software integrations** Connect the library to production projects through Unreal Engine and Blender plug-ins.

[All features](CAPABILITIES.en.md) · [Editor integrations](PRODUCT.en.md#bridge) · [Compatibility](guide/Compatibility.md)

<a name="inspect"></a>

## Powerful

### Professional asset analysis and inspection

SceneTrove brings geometry, materials, textures, technical properties and file dependencies together in each asset record. Artists can review visual quality and verify production requirements in the same workspace.

Links between formats, revisions and supporting files help teams assess asset quality, trace dependencies and review the impact of changes before committing to a selection or delivery.

- **Asset analysis** Read geometry, physical dimensions, material slots, texture properties and file references from supported assets.
- **3D and material inspection** Inspect models interactively with wireframes, face normals and UV checks. Review texture channels and material previews.
- **Dependencies and revisions** Trace references in both directions, link alternative formats, compare revisions and review recorded usage.
- **Custom quality checks** Apply production rules in batches and distinguish confirmed failures from assets that need further review.
- **Project delivery** Check dependencies and conflicts, export originals, transfer supported assets into projects and return selected assets to the library.

[3D inspection](CAPABILITIES.en.md#models) · [Textures and materials](CAPABILITIES.en.md#images) · [Dependencies and revisions](CAPABILITIES.en.md#relations) · [Quality checks](CAPABILITIES.en.md#checks)

<a name="search"></a>

## Advanced

### Multimodal search and AI collaboration

SceneTrove combines natural language, reference images and visual information from assets. Artists can describe their creative intent and search across the libraries they have permission to access.

Semantic search uses visual and textual evidence to rank candidates. Explicit filters apply verified technical properties. Native support for the Model Context Protocol (MCP) lets authorized AI assistants participate in asset management and selection.

- **Multimodal search** Search in English or Chinese, use a reference image, combine text and images or find similar assets.
- **Multiple views** Use source previews and indexed views when available. Review the visual evidence behind a match.
- **Technical filters** Combine semantic queries with type, dimension and color filters. Review matches, alternatives and uncertain results separately.
- **AI collaboration** Grant MCP clients access to search, organization, selection, inspection and delivery within a defined scope.
- **Local models** Run inference offline, rebuild indexes and switch versions. Models require separate setup. Deep search runs on explicit request.

[Semantic search](CAPABILITIES.en.md#search) · [Local models](guide/Notices/Consent.md) · [AI access and permissions](guide/MCP.md)

<a name="design"></a>

## Modern

### Modular architecture and local processing

SceneTrove combines a modular C# core with established specialist libraries, open file formats and standard protocols for managing, reading and exchanging digital assets.

The desktop and AI clients follow the same business rules. Core asset management works independently of AI, so teams can choose the models and editor integrations they need.

- **Desktop technology** .NET 10, Avalonia and SQLite power the desktop application and local catalog.
- **Modular design** Five areas cover libraries, asset records, search and selection, inspection, and delivery. The library manages writes.
- **Shared business rules** The desktop and MCP use the same permission checks, tasks, operation records and applicable confirmation and undo rules.
- **Local storage** Catalogs and indexes stay on the local machine. Core features work offline without a dedicated database server.
- **Process isolation** A separate process reads scene files. Local inference workers start on demand and can release resources when idle.

[Architecture](PRODUCT.en.md#architecture) · [Data and privacy](guide/Privacy.md) · [Backup and recovery](guide/Recovery.md)

<a name="open"></a>

## Open source

### Source code, builds and licensing

SceneTrove is free and open source for artists, independent developers and production teams. Users can inspect the implementation, build the software and adapt it to their production workflows.

The desktop application, local inference adapter and editor plug-ins share one repository. Users retain control of their original files and can back up, move and restore libraries independently.

- **Free to use** No subscription or account required. Core features work without an AI model.
- **Source availability** The repository includes the desktop core, search adapter and plug-ins for Unreal Engine and Blender.
- **Commercial use and customization** The desktop core and original Unreal Engine plug-in use [Apache-2.0](LICENSE), which permits commercial use, modification and redistribution under its terms.
- **Independent builds** Build instructions, dependency inventories, third-party notices and release verification tools are included.
- **Licensing** The Blender add-on uses [GPL-3.0-or-later](integrations/Blender/scenetrove_bridge/COPYING). [Separate terms](TERMS.md) apply to branding, third-party components and optional models.

[Source ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTrove-1.1.0-beta.1-Source.zip) · [Build guide](BUILD.md) · [UE plug-in source](integrations/UnrealEngine/SceneTroveBridge/README.md) · [Blender add-on source](integrations/Blender/scenetrove_bridge/README.md) · [Contribute](CONTRIBUTING.md)

[UE 5.9 source ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveBridge-UE5.9-Source.zip) · [Blender ZIP](https://github.com/sheeepa/SceneTrove/releases/download/v1.1.0-beta.1/SceneTroveBlender.zip)

---

<p align="center">
  <a href="https://github.com/sheeepa/SceneTrove/releases/tag/v1.1.0-beta.1"><strong>Download SceneTrove and checksums</strong></a> · <a href="PRODUCT.en.md">Product guide</a> · <a href="https://github.com/sheeepa/SceneTrove/issues/new/choose">Report an issue</a><br>
  <sub>When switching versions, back up first and <a href="guide/Changes.md">install fresh</a>. Windows may warn about an unknown publisher.</sub>
</p>
