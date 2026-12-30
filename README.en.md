<h1 align="center">Shijing 拾景</h1>

<p align="center"><strong>Your 3D asset library is already on your drive.</strong></p>

<p align="center">
  A free, open-source asset manager for environment artists, indie game developers and 3D creators.<br>
  Keep your folders. Find a model, inspect its materials and take the files it needs into your project.
</p>

<p align="center">
  <strong>1.0 Public Preview</strong> · Windows 11 x64 · English &amp; Chinese · Works offline · Optional AI
</p>

<p align="center">
  <a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingPortable.zip"><strong>Download portable ZIP</strong></a> ·
  <a href="https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingSetup.exe">Windows installer</a> ·
  <a href="https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1">Release &amp; checksums</a> ·
  <a href="QUICKSTART.md">Quick start</a> · <a href="#compare">Compare tools</a> ·
  <a href="README.md">简体中文</a>
</p>

![Shijing’s local gallery showing individual PNG renders and a separate GLB chair, with six items in the basket](media/gallery-en.png)

**No sign-up, no upload, no folder reorganization.** Link a folder you already use and start searching by name as batches become available. Filtering, inspection and export work without a model, system Python, Unreal Engine or Blender.

> [!IMPORTANT]
> **Unsigned preview.** Windows may show an unknown publisher or block the app. Download from [this repository’s release page](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1) and [check the SHA-256 digest](guide/Acceptance.md). A checksum verifies file contents, not the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file. Installation, upgrade, repair and uninstall have not been tested on a clean Windows system. Start with the portable ZIP and a separate test library. Back up originals and libraries first.

## You have 70 cm of wall space. Which chair fits?

You remember a green chair with a yellow cushion. The filename is a mystery. The render looks perfect, but you still need to know how wide the mesh is, how much geometry it adds and whether the textures are there.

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

<a name="compare"></a>

## How does Shijing fit your workflow?

**Try Shijing if you already own the files and spend too much time picking a usable mesh, tracking down its textures and getting the set into a project.** If your main task is team review, version control or building scenes inside a specific editor, start with the tools designed for that job.

| Tool | A good fit for | Where Shijing fits |
| --- | --- | --- |
| [Connecter Suite](https://connecterapp.com/) | Manage 3D libraries across 3ds Max, UE, Blender and more, with on-device AI tagging and MCP. | For a free, open-source Windows workflow, inspect Shijing’s reader, MCP permissions and both integrations in one repo. |
| [Eagle](https://en.eagle.cool/) | Collect references from the web and search by color, description or visual similarity. | Turn a reference into a shortlist of models, then compare measured dimensions, geometry and material slots. |
| [Kstudio Project Manager](https://3d-kstudio.com/product/project-manager/) | Browse models, materials and lights in 3ds Max, find similar assets and relink textures in batches. | Inspect static models from different sources before opening an editor, then choose UE or Blender as the destination. |
| [Adobe Bridge](https://www.adobe.com/products/bridge.html) | Edit metadata in bulk and organize creative files with collections and filters. | Follow reverse references to see which known models use a texture you’re about to change. |
| [Perforce P4 DAM](https://www.perforce.com/products/p4/p4-dam) | Review versions, annotate assets and inspect animations with a team on P4. | Link local folders and check a selection and its dependencies without setting up a version server. |
| [Anchorpoint](https://www.anchorpoint.app/) | Coordinate Git history and file locking for game projects and large art files. | Pick originals and dependencies in Shijing, then hand them off to your team’s version control. |

<details>
<summary>Compare 10 more tools for references, photography, scene building and asset sourcing</summary>

| Tool | A good fit for | Where Shijing fits |
| --- | --- | --- |
| [Billfish](https://www.billfish.cn/) | Capture web inspiration, organize references and search by image. | Use a reference to find candidates, then check model units, dimensions and missing files. |
| [Pixcall](https://pixcall.com/) | Sync assets across devices via cloud or removable storage. | Search across permitted local libraries and collect a selection in one basket. |
| [PureRef](https://www.pureref.com/handbook/) | Arrange references on a board to explore mood and composition. | Use a reference to find local models and save a scene plan with alternatives. |
| [digiKam](https://www.digikam.org/about/) | Organize a photo library, RAW files and photographic metadata. | For material work, isolate channels and inspect normal maps and tiling seams. |
| [XnView MP](https://www.xnview.com/en/xnviewmp/) | Browse, edit and convert a wide range of image formats. | Trace an image back to the materials and models that use it. |
| [Polygonflow Dash](https://www.polygonflow.io/) | Browse assets across UE5 projects, scatter objects and build environments in the editor. | Compare dimensions and triangle counts outside the project before deciding what to import. |
| [UE Content Browser](https://dev.epicgames.com/documentation/en-us/unreal-engine/content-browser-in-unreal-engine) | Organize, filter and use native assets in an Unreal project. | Review external references, source models and approved UE assets together before handoff. |
| [ResourceSpace](https://www.resourcespace.com/) | Run an open-source team DAM with metadata, search and workflows. | Inspect meshes and textures on a Windows workstation and export verified dependencies. |
| [Fab](https://dev.epicgames.com/documentation/en-us/fab/fab-documentation) | Discover and acquire assets for different engines on a marketplace. | Catalog licensed downloads alongside your own work and keep source notes. |
| [Chaos Cosmos](https://www.chaos.com/cosmos) | Choose curated 3D content for visualization in the Chaos ecosystem. | Build a shortlist from your own folders and files from multiple sources. |

</details>

*Product links lead to official documentation or product pages. These are workflow comparisons, not performance benchmarks. Features can vary by edition, plug-in and host version.*

## Explore the source

**Shijing is free to use.** The desktop, MCP server, readers, local inference adapter and original UE plug-in code use [Apache-2.0](LICENSE). The Blender add-on uses [GPL-3.0-or-later](integrations/Blender/shijing_bridge/COPYING). [Branding and artwork](guide/Notices/Brand.md), dependencies, host applications and optional models have separate terms.

The C# desktop uses Avalonia and stores library data locally in SQLite. When you open a model, a separate process reads the approved inputs on demand. Curious how Shijing finds a texture and decides whether it can read it? Start with [companion file handling](desktop/Adapters/Formats/CompanionReads.cs).

| Follow a question into the code | Start here |
| --- | --- |
| How does the desktop manage data? | [C# / .NET 10 and Avalonia](desktop/Avalonia) · [SQLite storage](desktop/Storage) · [Business modules](desktop/Modules) |
| How does a mesh reach the viewport? | [Isolated scene reader](desktop/SceneWorker) · [Format adapters](desktop/Adapters/Formats) · [Material viewport](desktop/Avalonia/MaterialViewport.cs) |
| What can an assistant access? | [MCP server](desktop/Mcp) · [Local search](desktop/Modules/Search) · [Optional Python encoder](tools/native_encoder.py) |
| How do editors receive assets? | [UE project plug-in](integrations/UnrealEngine/ShijingBridge/README.md) · [Blender add-on](integrations/Blender/shijing_bridge/__init__.py) |

[Complete source ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/Shijing-1.0.0-Source.zip) · [Build instructions](BUILD.md) · [Dependencies](DEPENDENCIES.md) · [Verification script](verify_preview.py) · [Redistribution terms](TERMS.md)

## Bring a real asset problem

**1.0 is in public preview.** Try finding, inspecting and exporting something from a pack you know well. Where did Shijing save you time? Where did you still reach for File Explorer? For a missed search, tell us the mode, what you expected and what came back. Redact private paths and leave out proprietary assets and project files.

[Report a search mismatch](https://github.com/sheeepa/Shijing/issues/new?template=02-search.md) · [Report a bug or suggest a feature](https://github.com/sheeepa/Shijing/issues/new/choose) · [Contribute](CONTRIBUTING.md) · [Security](SECURITY.md)
