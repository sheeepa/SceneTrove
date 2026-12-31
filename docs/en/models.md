# 3D models and viewport

Open Details for a parsed static OBJ, glTF, GLB or supported FBX 7.x model and choose View in 3D. Drag to orbit. Right-drag or hold Shift and drag to pan. Scroll to zoom. Use arrows for small adjustments, F to reset and 1–5 for Material, Clay, Wireframe, Face normals and UV checker. Change lighting or isolate a material slot. The inspector reports triangles, distinct vertex positions, known dimensions and mapped files. Unknown source units stay unknown.

![Static GLB inspection and measurements in the Chinese interface](../../media/model-zh.png)

## Materials and display limits

Static glTF 2.0 and GLB models with supported opaque materials, normals and UV coordinates use a separate verified reader and an on-demand PBR viewport in Material mode. Maps are limited to 512 pixels on the long edge. Three built-in floating-point environments affect illumination and reflections. Occlusion uses the red channel of an explicitly bound map only. The viewer can derive display tangents. Select a material slot to isolate it. Saving a cover captures the center square. A device or format failure returns to an available still with a reason.

Rescan an existing library to update previews. Supported static OBJ and FBX files can use the Clay material viewport when dependencies, material slots and proportions agree with the source record. Both reads share the 96 MiB limit. The viewer labels generated normals. Classic MTL materials without a declared metal channel use a nonmetallic preview. Existing covers and permissions stay with the unchanged revision.

Compatibility and other inspection modes retain base colors, reduced maps and simplified lighting. Face normals come from geometry. Skeletal meshes, animations, some compression schemes and UE packages have no interactive preview. Limits are 48 MiB for the main file, 96 MiB total and 500,000 triangles. Missing assets, budget limits and damaged meshes show a reason and use an available still. If access or files change, close the window and review the source.

Save view as cover records a square crop in your library for this revision. Restore default cover reverts the choice. The model stays untouched. A preview cannot validate an import into an engine.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Static models** | Orbit, pan, zoom, reset and select front, back or top views. Static OBJ, glTF, GLB and selected FBX 7.x inputs. Fall back to a still preview when needed. | Details › View in 3D |
| **Surface and geometry** | Switch between material, clay, wireframe, face normals and UV checker. Inspect dimensions, units, triangles, unique vertex positions, slots and external maps. | 3D view · Keys 1–5 |
| **Lighting and slots** | Isolate material slots. Switch between studio, daylight and dusk lighting. Eligible opaque glTF and GLB models can use the PBR viewport. | 3D view › Lighting |
| **Custom covers** | Save the current view to the gallery or restore the default. A custom cover does not replace search views. | 3D view › Save cover |
