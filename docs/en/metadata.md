# CSV and JSON exchange

Start from an exported sample and keep an unedited copy. Use an approved selection within one library.

## Edit a selection in a spreadsheet

1. Select 1–128 items in one library and open More → Metadata exchange · CSV / JSON. Export a sample first. The new Metadata-ID folder contains IDs, revisions, original names and personal metadata, including any private notes.
2. Edit a UTF-8 comma-separated table with headers or a JSON array of row objects. Each file can hold up to 4 MiB, 128 records and 32 columns. Keep library_id, asset_id and revision as text. A sheet without asset IDs and revisions can use a unique original name within the selection.
3. Import and map or skip each column. Try the headers name,title,category,tags,rating. Separate tags with semicolons to add several. Ratings run from 1 to 5. Aliases apply to the individual item. Keep the sample JSON arrays for aliases and fields. Compatible numbers convert to the existing unit.
4. Empty cells leave current data in place. To clear a value, leave it empty and list its key in clear. Use semicolons between title, category, description, rating, note and color. Review old and new values before confirming. Duplicate, ambiguous or unmatched rows and incompatible units stop the batch. Preview again after changing the file or the selected records.
5. Undo the last organization change to reverse an import. Originals, source permissions and usage rights stay unchanged. Undo keeps exported files.

## Minimal external CSV

Replace the sample name with a unique original name from the selection. Save as UTF-8. The preview should show the title and rating. If the match is missing or ambiguous, stop and use the identifiers and revision from the exported sheet.

```csv
name,title,rating
SampleAsset,Studio reference,4
```

Vocabulary import expects a separate JSON format. See [Records and tags](organize.md).
