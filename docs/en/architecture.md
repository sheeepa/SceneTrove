# Architecture and processes

SceneTrove is a modular C# application. Desktop and MCP actions share business rules and the library manages writes. Its five areas cover libraries, asset records, search and selection, inspection, and delivery.

![Shared application core, separate scene reader and optional local inference](../../media/guide/core-en.svg)

## Executable roles

| Executable | Role | Boundary |
| --- | --- | --- |
| SceneTrove.Avalonia.exe | Desktop and library session | Review sources, scope and sensitive actions locally |
| SceneTrove.Mcp.exe | Local stdio entry | Requires approval from the matching desktop. No self-authorization |
| SceneTrove.SceneWorker.exe | Isolated media reader | Verified with its dependencies. Keep builds separate |
| SceneTrove.PresetWorker.exe | Check preset processing | Data rules only. No user-provided executable script |

## Find the implementation

Use the following paths in the matching source release to trace the interface, application and editor integrations. This documentation package contains guides and media only.

```text
desktop/Avalonia/
desktop/Presentation/
desktop/StudioHost/
desktop/Modules/
desktop/Adapters/
desktop/Storage/
desktop/Mcp/ToolCatalog.cs
tools/native_encoder.py
integrations/UnrealEngine/SceneTroveBridge/
integrations/Blender/scenetrove_bridge/
```
