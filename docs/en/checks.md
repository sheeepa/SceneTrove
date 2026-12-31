# Specifications and batch reports

Check selection reviews dimensions, dependencies and rights. Specification checks compare readings against data rules. Verify units and thresholds on an item with known dimensions first.

## Set up the rules

Use More → Custom checks to create, duplicate or edit a preset. Import plain JSON or a .stcheck under the checks menu. Enable it separately. Editing increments the version. Enable the new version before making it the library default. Removing, replacing or disabling a default clears the selection.

Select items and open More → Batch checks and export. Check the readings, units and inclusive limits. Save a report or preset in a new location. Missing readings remain unknown. This UTF-8 JSON example uses an illustrative height range.

```json
{"format":1,"id":"local.height","publisher":"local","version":1,"rules":[{"field":"heightMm","unit":"mm","min":0,"max":800,"required":true}]}
```

Use mm for widthMm, depthMm and heightMm, px for widthPx and heightPx, and count for triangles and slots. Each preset has one to seven distinct fields. A missing optional reading is skipped. Vertex counts, per-channel bit depth and scripts are outside these numeric rules. Originals are unchanged.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Check a selection** | Check whole objects, size, triangles, slots, dependencies and rights. Separate matches, unknowns, alternatives, exclusions and stale references. Review visual exclusions manually. | More › Check selection |
| **Rule presets** | Create, copy, edit, import, export, enable, disable and remove data-only rules. Set a default, units, inclusive bounds and required fields. Import JSON or .stcheck. | Custom checks / Review quality |
| **Validation reports** | Inspect readings, ranges and status for one asset or preview and export batch reports as JSON. Flag missing readings. | Review quality / Batch checks |
