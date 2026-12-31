# Records, categories and tags

Original names and relative paths come from disk. Display names, categories, tags, ratings, notes and custom fields belong to the catalog. Use a shared vocabulary to organize records without renaming source files.

## Edit a batch and undo

Select assets in the gallery and choose Organize. Change only the intended fields. Review each difference and search again after applying. Use More → Undo organization edit for an eligible recent batch.

Batch editing supports up to 128 items. Review changes before applying them. Unspecified fields stay intact. Metadata and the current undo record share a 4 MiB limit. A batch that would exceed the limit is rejected in full. Result cards explain matches on the original name, title, tags, item aliases, category or description.

## Manage categories and tags

- Open More → Categories and tags. Select tags or categories. Counts include visible items only. Each item counts once per parent. Order by usage, full path or recent vocabulary edits. Start typing during a batch edit to see suggestions.
- Enter a full path such as Furniture/Chairs. Select a tag to edit its library aliases and #RRGGBB color. Each alias points to one tag. An existing item alias still applies only to that item. Tag colors and item colors are independent.
- Use a new destination to rename or move a branch. Merge into an existing path. Resolve conflicts and review both values and visible counts first. Children follow. Personal decisions and pack exceptions stay in place. Search and smart collections use the new path. Category tree includes descendants. Use the vocabulary menu to undo the latest change.
- Export JSON writes Vocabulary.json with a categories array of paths and a tags array of objects with path, aliases and color. Import adds new terms and extends existing aliases. Exports include visible paths in use and omit personal aliases, counts and rename history. Use UTF-8 with at most 4 MiB and 2,048 definitions. Review the file before sharing.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Asset records** | Edit display names, categories, descriptions, nested tags, aliases, ratings, colors and notes. Mark whole objects, parts, groups or unknown composition. | Organize / Notes |
| **Custom fields** | Create, change or remove text, enum and numeric fields with units or allowed values. | Organize › Custom fields |
| **Batch editing** | Edit up to 128 items per batch in one library. Preview differences, preserve unspecified fields, check revisions and undo the last batch. | More › Organize |
| **Vocabulary** | Sort by usage, path or recent edits. Find aliases, color tags, rename, move or merge branches, inspect impact, undo and exchange JSON vocabularies. | Categories and tags |
| **CSV and JSON** | Export records, map or skip columns and clear selected fields explicitly. Check IDs and revisions or match external rows to a unique original name in the selection. | Metadata exchange |
| **Sources and rights** | Record purchase history, author, license version and evidence. Track project use, copying or repair, and redistribution separately. Records confer no rights. | Details › Source and license |
