<h1 align="center">Shijing 拾景</h1>

<p align="center">Our ambition</p>
<h2 align="center">Build the world’s most comprehensive and powerful open-source asset manager, with the most modern architecture in its class.</h2>

<p align="center">
  <strong>One library for artists and AI agents, from the first reference image to the assets behind an entire project.</strong><br>
  Cross-library search · 3D and material inspection · Dependency tracking · Unreal and Blender round trips · MCP
</p>

<p align="center">
  <strong>Free and open source</strong> · Local-first · No account required · English &amp; Chinese · Windows 11 x64 · <strong>1.0 Public Preview</strong> · Unsigned
</p>

<p align="center">
  <a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingPortable.zip"><strong>Download portable ZIP</strong></a> ·
  <a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingSetup.exe">Windows installer</a> ·
  <a href="https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1">Release &amp; checksums</a> ·
  <a href="QUICKSTART.md">Quick start</a> · <a href="#compare">35-tool comparison</a> · <a href="#features">All features</a> · <a href="#architecture">Architecture</a> ·
  <a href="README.md">简体中文</a>
</p>

![Shijing’s local gallery showing individual PNG renders and a separate GLB chair, with six items in the basket](media/gallery-en.png)

<a name="compare"></a>

## Shijing vs. 34 asset tools

**✓** documented · **⁺** optional or conditional · **—** unverified or outside scope, not a claim of absence. Product names link to sources.

| Product | Library | Image match | AI | Inspect | Dependencies | Versions | Delivery | MCP | Open source |
| :--- | :--- | :---: | :--- | :--- | :---: | :---: | :--- | :---: | :---: |
| **[Shijing](guide/Compatibility.md)** | **[Libraries, smart sets](guide/Guide.en.md)** | **[✓⁺](guide/Notices/Consent.md)** | **[Text + image⁺](guide/Notices/Consent.md)** | **[3D, PBR, RGBA](guide/Compatibility.md)** | **[Two-way](desktop/Modules/Relations)** | **[Revision diff](desktop/Modules/Relations)** | **[UE](guide/UE.md) / [Blender](guide/Blender.md)⁺** | **[✓⁺](guide/MCP.md)** | **[✓](TERMS.md)** |
| [Connecter Suite](https://connecterapp.com/) | 3D libraries, tags | — | Local tags | 3D | [External](https://designconnected.zendesk.com/hc/en-us/articles/39457986207890-External-References-View) | [✓](https://designconnected.zendesk.com/hc/en-us/articles/10902795121426-Adding-Asset-Versions-to-the-Version-Control) | 3ds Max, UE, Blender | ✓ | — |
| [Kstudio Project Manager](https://3d-kstudio.com/product/project-manager/) | Models, materials, lights | ✓ | Text, similarity | 3D, materials | Relink | — | 3ds Max | — | — |
| [Perforce P4 DAM](https://www.perforce.com/products/p4/p4-dam) | Bundles, metadata | — | Auto-tags | 3D, animation, markup | Model refs | P4 | Team review | — | — |
| [Unity Asset Manager](https://docs.unity.com/en-us/asset-manager/basic-concepts) | Folders, fields | — | — | [3D](https://docs.unity.com/en-us/asset-manager/preview-generation-3d-model) | [✓](https://docs.unity.com/en-us/asset-manager/asset-dependencies) | ✓ | [Unity Editor](https://docs.unity3d.com/Packages/com.unity.asset-manager-for-unity@1.0/manual/index.html) | — | — |
| [Anchorpoint](https://www.anchorpoint.app/) | [Art metadata](https://docs.anchorpoint.app/assets/browser/) | — | [Tagging](https://docs.anchorpoint.app/assets/ai-tagging/) | [3D thumbnails](https://docs.anchorpoint.app/assets/browser/) | — | Git | File locking | — | — |
| [UE Content Browser](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | Project assets, collections | — | Semantic⁺ | [Static mesh](https://dev.epicgames.com/documentation/en-us/unreal-engine/static-mesh-editor-ui-in-unreal-engine) | [Graph](https://dev.epicgames.com/documentation/en-us/unreal-engine/reference-viewer-in-unreal-engine) | [Diff⁺](https://dev.epicgames.com/documentation/unreal-engine/ue-diff-tool-in-unreal-engine) | Migration | [Editor⁺](https://dev.epicgames.com/documentation/unreal-engine/unreal-mcp-in-unreal-editor) | — |
| [Blender Asset Browser](https://docs.blender.org/manual/en/5.0/editors/asset_browser.html) | Catalogs, tags | — | — | Thumbnails | Append | — | Link, append | — | [✓](https://github.com/blender/blender/blob/main/COPYING) |
| [Polygonflow Dash](https://www.polygonflow.io/) | UE projects | — | Auto-tags | UE scenes | — | — | UE5 set dressing | — | — |
| [NVIDIA USD Search](https://github.com/NVIDIA-Omniverse/usd-search) | OpenUSD scenes | ✓ | Hybrid | Spatial filters | — | — | Search API | — | ✓ |
| [Eagle](https://en.eagle.cool/) | References, smart folders | ✓ | Text, tags | [3D thumbnails](https://en.eagle.cool/support/article/supported-3d-file-formats-for-thumbnail-preview-what-about-3ds-max-and-maya) | — | — | Web capture | [Plug-in](https://en.eagle.cool/blog/post/eagle-plugin-mcp-skill) | — |
| [Billfish](https://www.billfish.cn/) | Design assets, tags | ✓ | Recognition | Previews | — | — | Web capture | — | — |
| [Pixcall](https://pixcall.com/) | Tags, colors | — | — | 3D preview⁺ | — | — | Device sync | — | — |
| [Adobe Bridge](https://www.adobe.com/products/bridge.html) | Collections, metadata | — | — | Creative files | — | — | Creative Cloud | — | — |
| [PureRef](https://www.pureref.com/handbook/features/) | Boards, groups | — | — | Images, notes | — | — | Image export | — | — |
| [Allusion](https://github.com/allusion-app/Allusion) | [Nested tags, folders](https://allusion-app.github.io/) | — | — | Images | — | — | Local library | — | ✓ |
| [TagStudio](https://github.com/TagStudioDev/TagStudio) | Tags, custom fields | — | — | Images, STL | — | — | In-place catalog | — | ✓ |
| [digiKam](https://www.digikam.org/about/) | Albums, metadata | [✓](https://docs.digikam.org/en/left_sidebar/similarity_view.html) | [Faces](https://docs.digikam.org/en/left_sidebar/people_view.html) | RAW, video | — | [Edits](https://docs.digikam.org/en/right_sidebar/versions_view.html) | Camera import | — | ✓ |
| [XnView MP](https://www.xnview.com/en/xnviewmp/) | Files, metadata | — | — | Image comparison | — | — | Batch convert | — | — |
| [Adobe Lightroom](https://helpx.adobe.com/lightroom/desktop/organize-photos/organize-photos.html) | Albums, stacks | — | Natural language | Photos | — | [Edits](https://helpx.adobe.com/lightroom/web/share-your-work/review-and-download/view-versions.html) | Photo editing | — | — |
| [Immich](https://github.com/immich-app/immich) | Self-hosted photos | — | [CLIP, faces](https://docs.immich.app/features/searching/) | Photos, video | — | — | Shared albums | — | ✓ |
| [PhotoPrism](https://www.photoprism.app/features) | Albums, filters | — | Faces | Photos, duplicates | — | — | Album links | — | [✓](https://github.com/photoprism/photoprism) |
| [Synology Photos](https://www.synology.com/en-global/dsm/feature/photos) | Conditional albums | — | Faces, objects | Photos, video | — | — | NAS backup, sharing | — | — |
| [ResourceSpace](https://www.resourcespace.com/) | Metadata, collections | [✓⁺](https://www.resourcespace.com/knowledge-base/plugins/clip-ai-smart-search) | [CLIP search⁺](https://www.resourcespace.com/knowledge-base/plugins/clip-ai-smart-search) | Images | — | — | Team workflows | [✓](https://www.resourcespace.com/knowledge-base/api/mcp) | ✓ |
| [Daminion](https://daminion.net/) | Team assets, keywords | Similar files | Keywords | [3D](https://daminion.net/docs/3d-asset-management/exploring-the-3d-viewer/) | — | Rollback | On-premises, cloud | — | — |
| [Bynder](https://www.bynder.com/en/products/digital-asset-management/) | Brand assets, fields | [✓](https://support.bynder.com/hc/en-us/articles/13812016590354-Search-by-Image) | Natural language | [Asset details](https://support.bynder.com/hc/en-us/articles/360016051239-View-Assets-in-the-Asset-Bank) | — | [History](https://support.bynder.com/hc/en-us/articles/360016051239-View-Assets-in-the-Asset-Bank) | Approval, delivery | [✓](https://support.bynder.com/hc/en-us/articles/39027548047890-Understanding-Bynder-MCP) | — |
| [Canto](https://www.canto.com/) | Brand library | [Similarity⁺](https://www.canto.com/product/ai-visual-search/) | [Visual search⁺](https://www.canto.com/product/ai-visual-search/) | [Video frames](https://www.canto.com/product/ai-visual-search/) | — | [✓](https://support.canto.com/hc/en-us/articles/23002229743889-How-Versions-work) | Review, templates | [✓](https://support.canto.com/hc/en-us/articles/53828872099217-How-to-Set-up-DAM-MCP) | — |
| [Iconik](https://www.iconik.io/) | Media, metadata | — | Contextual | Media review | — | ✓ | Review, publishing | [✓](https://app.iconik.io/mcp/docs/) | — |
| [Frame.io](https://frame.io/) | Collections, metadata | — | Transcription | Media feedback | — | [Stacks](https://help.frame.io/en/articles/9101068-versioning-in-frame-io) | Approval, sharing | — | — |
| [Kitsu](https://github.com/cgwire/kitsu) | Animation & VFX | — | — | [Playlists](https://kitsu.cg-wire.com/guides/review-publishing/playlist/) | — | [Review cuts](https://kitsu.cg-wire.com/guides/review-publishing/playlist/) | Team delivery | — | ✓ |
| [Flow Production Tracking](https://www.autodesk.com/products/flow-production-tracking/overview) | Shots, assets, tasks | — | — | Media review | — | [Submissions](https://help.autodesk.com/cloudhelp/ENU/SG-Supervisor-Artist/files/sa-review-approval/SG_Supervisor_Artist_sa_review_approval_sa_submitting_work_html.html) | Production pipeline | — | — |
| [Fab](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | Marketplace | — | — | [3D](https://dev.epicgames.com/documentation/fab/using-the-3d-editor-in-fab) | — | — | UE, Unity assets | — | — |
| [KitBash3D Cargo](https://kitbash3d.com/pages/cargo) | Models, materials, HDRIs | ✓ | Text, similarity | — | — | — | UE, Blender & more | — | — |
| [Chaos Cosmos](https://www.chaos.com/cosmos) | Models, materials, skies | — | Generation | — | — | — | V-Ray, Corona & more | — | — |
| [Blendkit](https://www.blendkit.com/) | Models, materials, brushes | — | — | — | — | — | Blender | — | — |

**How to read the table.** Image matching includes reference images and visual similarity. Inspection distinguishes thumbnails from 3D views. Versions can mean edit history, revision comparisons or source control. The entries describe the named workflows, not identical feature sets. The open-source column concerns the software, not the assets it manages.

This selection spans 3D libraries, creative tools, team DAM, production tracking and marketplaces. It draws on official documentation, including optional plug-ins and paid plans. It is not an exhaustive census or a head-to-head benchmark. [Suggest a correction with a source](https://github.com/sheeepa/Shijing/issues/new?template=03-suggestion.md).

<a name="features"></a>

## Inside Shijing 1.0 · 21 workflows, 84 things to try

**One free, open-source app, from first scan to editor handoff and back.** Pick a familiar asset pack and follow it through the table.

| Area | ① | ② | ③ | ④ |
| :--- | :--- | :--- | :--- | :--- |
| **Intake** | Link folders in place | Collect copies | Drop files or folders | Collect from ZIP |
| **Sources** | Scan in batches | Search indexed batches | Browse offline records | Verify media on reconnect |
| **Identity** | Distinguish assets from files | Link alternate formats | Pick a preferred format | Unlink mistaken matches |
| **Packs** | Assign a primary pack | Group by directory | Share pack metadata | Keep item exceptions |
| **Metadata** | Nested tags and aliases | Ratings and notes | Custom fields | Track sources and rights |
| **Batch edits** | CSV / JSON exchange | Preview changes | Check revisions | Undo the last batch |
| **Search** | Names and paths | Titles and tags | Explain matches | Save smart collections |
| **Filters** | Width, depth and height | Color and format | Combine or exclude rules | Flag unknown values |
| **Local AI⁺** | English or Chinese text | Image search | Image + text | Explicit deep review |
| **Selection** | Scope access by pack | Read-only cross-library search | Shared basket | Pin revisions in collections |
| **Decisions** | Compare 2–4 items | Picks and alternatives | Record decisions | Flag stale links |
| **3D inspection** | Material and clay | Wireframe and face normals | UV checker | Isolate a material slot |
| **Mesh details** | Triangle and position counts | Measured size and units | Switch lighting rigs | Save a view as the cover |
| **Textures** | Isolate RGBA channels | Check tiling and seams | Normals and ORM | Preview on a sphere |
| **Dependencies** | Trace model to map | Find known users | Find shared or missing files | Compare revisions |
| **Validation** | Check a selection | JSON rule presets | Check units and bounds | Export batch reports |
| **File delivery** | Export originals | Include dependencies | Check name conflicts | Keep receipts |
| **Editor exchange⁺** | Preflight and simulation | Return a UE selection | Return Blender assets | Guarded withdrawal |
| **MCP clients⁺** | Pair on desktop | Grant per operation | Separate path and file access | Revoke per connection |
| **Recovery** | Verify backup before upgrade | Migration ZIP | Restore separately | Reauthorize sources |
| **Jobs** | Pause and resume | Cancel indexing | Set preview cache size | Release idle AI workers |

**⁺** Smart search needs a [compatible local component and index](guide/Notices/Consent.md). [MCP](guide/MCP.md) is off by default. [Unreal](guide/UE.md) and [Blender](guide/Blender.md) integrations are separate downloads for the [tested host versions](guide/Compatibility.md). A missing measurement stays unknown. Shijing tracks usage rights you record and cannot grant a license for an asset.

## How much of your project depends on one texture?

You’re about to replace a wood grain texture. Which materials reference it? Which models share it? Which revision went into the engine last time? Could an AI assistant help organize two asset packs without ever seeing the original file paths?

One asset can span many files, and one file can serve many assets. Shijing connects files, assets, dependencies, revisions and project usage records so you can trace where something came from and what a change could affect.

**Your files stay under your control.** Link folders in place. Even offline, with no AI component installed, you can search, filter, inspect and export originals. References reflect known relationships within your permissions. An empty list cannot rule out other uses.

## From reference to project, one chair at a time

You have **70 cm of wall space**. You remember a green chair with a yellow cushion. The filename is a mystery. The render looks perfect, but you still need to know how wide the mesh is, how much geometry it adds and whether the textures are there.

**Take the GLB in the screenshot below.** At 641 mm wide, it leaves 59 mm to spare in a 700 mm gap. You can also see 3,536 triangles, four material slots and four preview textures before you open a project.

![Shijing’s 3D viewer showing a lounge chair measuring 641 × 681 × 914 mm, with 3,536 triangles and four material slots](media/model-zh.png)

*The square renders in the gallery are PNGs. Here the 3D viewer shows the mesh itself, with the interface set to Chinese. Lighting is simplified. Check the final material in your target editor.*

| What you need to know | Try this in Shijing |
| --- | --- |
| What if I only remember the look? | Search names, relative paths, titles and tags. With the optional local search component, try a description in English or Chinese, a reference image or both. |
| Will it fit? | Set the maximum width to **700 mm**. Narrow by depth, height, dominant color or format. Items with unknown measurements stay separate. Save a frequent filter as a smart collection. |
| Which one should I keep? | Compare **two to four** assets side by side. In the viewer, use <kbd>1</kbd> through <kbd>5</kbd> for material, clay, wireframe, face normals and UV checker views. |
| What else uses this texture? | Follow a model’s material and texture references, or start from a texture and trace known users. Review missing files, revision changes and unresolved links. |
| Can I come back to this selection? | Add items from approved libraries to one basket. Save your picks, alternatives and reasons as a scene plan. Stale references get flagged when you reopen it. |

| Inspect a texture | Assemble a prop set |
| :---: | :---: |
| [![Texture inspector with RGBA channel controls, tiling and sphere preview](media/image-en.png)](media/image-en.png) | [![Six props in the selection basket, shown with the Chinese interface](media/basket-zh.png)](media/basket-zh.png) |
| Isolate RGBA channels, look for seams and check normals or packed ORM maps. Preview adjustments leave the original intact. | Review dimensions, dependencies and recorded usage rights, then export the originals and verified companion files. |

Inspect static **GLB, glTF, OBJ and supported FBX 7.x** models, plus **PNG, JPEG, TGA, Radiance HDR and supported EXR** images. See the [compatibility matrix](guide/Compatibility.md) for tested cases and limits.

## Try it with one small folder

> [!IMPORTANT]
> **Unsigned preview.** Windows may show an unknown publisher or block the app. Download from [this repository’s release page](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1) and [check the SHA-256 digest](guide/Acceptance.md). A checksum verifies file contents, not the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file. Installation, upgrade, repair and uninstall have not been tested on a clean Windows system. Start with the portable ZIP and a separate test library. Back up originals and libraries first.

1. **Launch.** Extract the entire portable ZIP to a new writable folder and run `App\Shijing.Avalonia.exe`. The .NET runtime is included.
2. **Link.** Create a library in an empty directory. Choose **Link folder** to leave your assets where they are, or **Collect files** for independent copies.
3. **Pick.** Press <kbd>Ctrl</kbd> + <kbd>F</kbd> to search. Double-click to inspect. Press <kbd>Ctrl</kbd> + <kbd>B</kbd> to add to the basket. Check dependencies and export the files to a new folder.

[User guide](guide/Guide.en.md) · [FAQ](FAQ.md) · [Backup, migration and recovery](guide/Recovery.md) · [Changes](guide/Changes.md)

## From your library into Unreal or Blender, and back

Exporting files requires no plug-in. For editor-side import, reuse and return, download the integration you need. **The desktop app and both integrations live in this repository.**

| Tested host | Workflow to try | Get it |
| --- | --- | --- |
| **Unreal Engine 5.9.0** · Win64 · CL 61469031 | Import a single-slot static FBX with a PNG and locate it in the Content Browser. Selected `.uasset` groups containing a static mesh, material and texture were also tested for reuse and return. | [Plug-in source ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBridge-UE5.9-Source.zip) · [Build guide](guide/UE.md) |
| **Blender 5.2.3 LTS** · Windows | Import a self-contained static single-mesh GLB or PNG. Save, reopen, reuse or return it. Withdrawal is limited to eligible new items from that batch. | [Add-on ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBlender.zip) · [Setup guide](guide/Blender.md) |

Build the UE plug-in with your own licensed engine and C++ toolchain. Blender verification covered background data operations. Start in a separate test project. Other editor versions, animation, rigs and complex materials are outside the tested scope.

## Search with a picture or ask an assistant

**Local visual search.** Pick a PNG or JPEG and add a phrase like “wooden arms, green backrest.” Filter by measured width, then expand similar matches to inspect them individually. Deep review runs only when you request it. Search can miss relevant items or suggest the wrong subject. Name search is always available.

Smart search requires a [complete offline component and compatible index](guide/Notices/Consent.md). The Windows downloads neither include nor automatically fetch model weights or a Python inference environment.

**Model Context Protocol (MCP).** Ask a compatible assistant to “find chairs no wider than 70 cm in these two packs.” You choose the libraries, packs and operations available to each connection.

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

MCP is off by default. Approve connections in the desktop app. File paths, original contents and write operations require separate grants. Revocation stops future access but cannot recall data already shared. External clients may forward content to other services.

[Pairing, permissions and revocation](guide/MCP.md) · [Privacy](guide/Privacy.md)

</details>

<a name="architecture"></a>

## A modern architecture you can inspect

**One C# core, two ways to work.** Shijing is a modular monolith built on .NET 10. Its modules cover libraries, asset records, search and selection, inspection, and delivery. The Avalonia desktop and MCP clients share application logic. An assistant needs desktop approval to act on your library.

- **Each library owns its data.** Every library has its own [SQLite store](desktop/Adapters/Storage/CatalogStore.cs) with a single writer. Cross-library queries require explicit access. Each library can be [backed up and restored](desktop/StudioHost/LibraryBackup.cs) independently.
- **Readers have boundaries.** A separate process parses static scenes with SharpGLTF and Prowl.Clay. When a model asks for another file, the [companion file reader](desktop/Adapters/Formats/CompanionReads.cs) checks the request first.
- **AI is optional by design.** The [local inference worker](desktop/Adapters/ModelServices/ModelWorker.cs) runs on demand without direct write access to a library or project. Disabling it preserves your index and manual edits.

### Free to use, with the full source available

**Shijing is free to use.** The desktop, MCP server, readers, local inference adapter and original UE plug-in code use [Apache-2.0](LICENSE). The Blender add-on uses [GPL-3.0-or-later](integrations/Blender/shijing_bridge/COPYING). [Branding and artwork](guide/Notices/Brand.md), dependencies, host applications and optional models have separate terms.

| Follow a question into the code | Start here |
| --- | --- |
| How does the desktop manage data? | [C# / .NET 10 and Avalonia](desktop/Avalonia) · [SQLite storage](desktop/Storage) · [Business modules](desktop/Modules) |
| How does a mesh reach the viewport? | [Isolated scene reader](desktop/SceneWorker) · [Format adapters](desktop/Adapters/Formats) · [Material viewport](desktop/Avalonia/MaterialViewport.cs) |
| What can an assistant access? | [MCP server](desktop/Mcp) · [Local search](desktop/Modules/Search) · [Optional Python encoder](tools/native_encoder.py) |
| How do editors receive assets? | [UE project plug-in](integrations/UnrealEngine/ShijingBridge/README.md) · [Blender add-on](integrations/Blender/shijing_bridge/__init__.py) |

[Complete source ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/Shijing-1.0.0-Source.zip) · [Build instructions](BUILD.md) · [Dependencies](DEPENDENCIES.md) · [Verification script](verify_preview.py) · [Redistribution terms](TERMS.md)

## Help shape Shijing’s next release

**1.0 is in public preview. We want to hear how it works on real projects before the stable release.** Try finding, inspecting and exporting something from a pack you know well. Where did Shijing save you time? Where did you still reach for File Explorer? For a missed search, tell us the mode, what you expected and what came back. Redact private paths and leave out proprietary assets and project files.

[Report a search mismatch](https://github.com/sheeepa/Shijing/issues/new?template=02-search.md) · [Report a bug or suggest a feature](https://github.com/sheeepa/Shijing/issues/new/choose) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md)
