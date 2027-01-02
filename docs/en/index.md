# SceneTrove product handbook

**1.1.0-beta.1 · Unsigned prerelease**  Search a connected UE project, press Alt+B to select saved assets and navigate back to an asset or pack. This beta adds local pack detection rules, granular MCP grants and project-scoped search. Use a fresh directory and test library. Keep the stable build and independent backups.

**Next-Generation Open-Source Digital Asset Management**

SceneTrove catalogs images, textures, static models and supported project files locally. Link existing folders without moving your assets. Organize, search by name, inspect and retrieve originals offline without an account or AI model.

[Install](install.md)　 /　 [Create your first library](quick.md)　 /　 [Supported formats](formats.md)　 /　 [Troubleshoot](troubleshoot.md)

![Library navigation, gallery and asset details](../../media/gallery-en.png)

## Choose a workflow

| Area | Where to start |
| --- | --- |
| Comprehensive | [Link or collect](sources.md), [packs](packs.md), [cross-library selection](across.md), [delivery](export.md), [recovery](backup.md) |
| Powerful | [3D inspection](models.md), [texture channels](images.md), [dependencies](relations.md), [batch checks](checks.md) |
| Advanced | [Multimodal search](smart.md), [local inference](components.md), [MCP tool reference](tools.md) |
| Modern | [Architecture](architecture.md), [task controls](tasks.md), [privacy](privacy.md) |
| Open source | [Independent builds](build.md), [licensing and contributions](license.md) |

## Version and scope

This handbook covers the unsigned **1.1.0-beta.1** release for Windows 11 x64, library format 4. The app does not update itself. Extracted installer and portable files were compared and launched in isolation. Clean-system installation, repair, uninstall, system IME, physical drag and system clipboard behavior remain unverified.

> This edition uses SceneTrove application, library, MCP, plug-in and archive identifiers. Install fresh. Keep older Shijing data with the matching software and backups. See [Switching versions](install.md).

## What changed in 1.1.0-beta.1

[Search a connected project and navigate between apps](unreal.md). See the [new MCP grants and tools](tools.md) and [pack detection rules](packs.md).

This version has its own installer identity and data paths. Launch `SceneTrove.Avalonia.exe` and configure `SceneTrove.Mcp.exe` for MCP. The UE module is `SceneTroveBridge` and Blender operators use `scenetrove.` as a prefix. Use matching `SceneTroveArchive.json` manifests. Previous receipts and libraries do not transfer automatically. Install the desktop and editor plug-ins separately. See [Versions and paths](install.md).
