# Shijing 拾景

**A local art asset library for Windows** · [简体中文](README.md) · [Quick start](QUICKSTART.md) · [FAQ](FAQ.md) · [Privacy](guide/Privacy.md)

Find a chair across several folders, inspect its materials and dimensions, then collect the model and the textures it needs. Shijing keeps the existing folders in place and brings the selection into one view.

![Shijing gallery showing original product renders, favorites, a basket and a GLB chair](media/gallery-en.png)

## Windows 1.0.0 preview

**Unsigned preview.** Windows may show an unknown publisher or block the app. Check the version and SHA-256 against Releases in `sheeepa/Shijing`. A hash checks file contents only. It cannot identify the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file.

Installation, upgrade, repair and uninstall have not been exercised on a clean Windows system. Start with the portable ZIP and a separate test library. Keep backups of originals and libraries.

[Release and checksums](https://github.com/sheeepa/Shijing/releases/tag/v1.0.0-preview.1) · [Per-user installer](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingSetup.exe) · [Portable ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingPortable.zip)

Use Windows 11 x64. The desktop includes its .NET runtime. Basic workflows require no account, system Python, model or host application. See [Compatibility](guide/Compatibility.md) for the tested scope.

1. Check the download source and SHA-256 checksum. Extract the complete portable archive to a new writable directory and open `App\Shijing.Avalonia.exe`.
2. Create a library. Choose **Link folder** to browse originals in place or **Collect files** to keep separate copies.
3. Press Ctrl+F and type part of a name. Check measurements, format and missing files. Add assets to the basket and export a selection.

## From a folder to a usable selection

| Task | In Shijing |
| --- | --- |
| Check the fit | Compare filenames, titles and confirmed tags. Filter on format, verified color and measured dimensions. Missing measurements stay unknown. |
| Review dependencies | Inspect materials, missing textures and other visible assets using a file. |
| Keep a shortlist | Select several items, compare, favorite or collect them in a shared basket. |
| Take the files with you | Preview the export and retrieve originals with verified dependencies. Use a separate migration archive when moving a library. |

![Inspecting channels of an original ceramic cup image](media/image-en.png)

*The square thumbnails are original rendered stills. The GLB chair is a separate 3D asset.*

![The static GLB chair in the Chinese 3D viewer showing materials, lights and dimensions](media/model-zh.png)

*The viewport uses simplified lighting. Check final materials in the destination application.*

## Optional connections

**Local semantic search** requires a compatible, separately authorized offline component. Search by text, image or both. Suggestions may miss a relevant object or show a different subject. Deep review runs only on explicit request. [Model requirements and terms](guide/Notices/Consent.md)

**MCP access** starts disabled. Pair locally and approve each client's libraries, packs and operations. Paths and original file content need separate permission. Check how the external client handles your information. [Configuration and revocation](guide/MCP.md)

**Project delivery** supports ordinary file export and manual import. Host adapters, where available, are separate. Check the host version and license before using an isolated test project. Neither desktop package includes an editor or add-on.

[Guide](guide/Guide.en.md) · [Install and verify](guide/Acceptance.md) · [Recovery](guide/Recovery.md) · [Changes](guide/Changes.md) · [Feedback](CONTRIBUTING.md) · [Security](SECURITY.md)

## Source and builds

[All source (desktop, UE and Blender)](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/Shijing-1.0.0-Source.zip) · [Build instructions](BUILD.md) · [Source layout and dependencies](DEPENDENCIES.md) · [Verification script](verify_preview.py)

The desktop, MCP server, readers and local inference adapter use [Apache-2.0](LICENSE). Source builds use a generic icon and separate installer identity. Names, official artwork and screenshots have [separate terms](guide/Notices/Brand.md).

[Blender source](integrations/Blender/shijing_bridge/__init__.py) · [Install ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBlender.zip) · [Blender guide](guide/Blender.md) · [GPL-3.0-or-later](integrations/Blender/shijing_bridge/COPYING)

Desktop, UE and Blender sources share this repository. For Blender, install only `ShijingBlender.zip`. The original Apache notices are retained.

[UE 5.9 plug-in source](integrations/UnrealEngine/ShijingBridge/README.md) · [Standalone source ZIP](https://github.com/sheeepa/Shijing/releases/download/v1.0.0-preview.1/ShijingBridge-UE5.9-Source.zip) · [Build and use](guide/UE.md)

Inspect dependencies, reuse static assets and return selected meshes from the Content Browser. The original plug-in code uses Apache-2.0. Compile with your own UE 5.9.0 installation and C++ toolchain. The desktop works without either integration.

## Licensing

Read [Usage and redistribution](TERMS.md) and the included `Notices`. Original code, dependencies, branding and optional models have distinct terms. The files offered with each release define its distribution scope.
