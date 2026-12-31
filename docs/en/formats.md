# Formats and limits

Catalog visibility, interactive viewing, semantic search and host import are separate capabilities. Check parsing status before deciding how to use a file.

## Files and previews

| Input | Available operations | Limits |
| --- | --- | --- |
| PNG, JPEG, TGA | [Inspect images and channels](images.md), thumbnails, verified color data | Search references accept PNG or JPEG only |
| Radiance HDR, EXR | Floating-point display and exposure | Verified single-part scanline EXR only. Exposure changes the preview |
| glTF 2.0, GLB | Static geometry, dimensions, materials and available textures | The [PBR viewport](models.md) requires supported materials, normals and UVs |
| Static OBJ, FBX 7.x | Supported interactive views, readings and dependencies | Missing references or units can leave materials or dimensions incomplete |
| .uasset, .umap | Recognized package information, available previews and verified references | No interactive UE package viewport. No general map, script or arbitrary dependency transfer |
| .uproject, .uplugin, .mtl, .bin, .uexp, .ubulk, .uptnl | Grouping markers or companion files | Registration does not establish independent selection or migration support |
| ZIP | [Collect copies](sources.md) or [restore a migration](move.md) | Use the startup restore action for migration ZIPs |
| CSV, JSON | [Metadata sheets](metadata.md), vocabulary and [check rules](checks.md) | Each importer validates its own format |

## Host exchange

Separate integrations target [UE 5.9.0 CL 61469031](unreal.md) and [Blender 5.2.3 LTS](blender.md). Previous isolated runs used single-slot static FBX plus PNG, standalone UE packages, static single-mesh GLB and PNG. Each route has different limits. Other versions are unverified.

**Integration preview**  Module, command, archive and receipt identifiers changed. Host observations refer to earlier builds. This revision has source and desktop protocol checks only. Use the matching plug-in in a separate test project.
