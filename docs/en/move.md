# Move a library by ZIP

A file export preserves files. A migration ZIP can include a complete catalog snapshot alongside selected files. Inspect the scope of the whole snapshot before sharing.

## Export and restore

1. Select the items to bring along. In the cross-library tools choose Library migration ZIP with selected files. Choose a separate local destination. Review each original, dependency and permission, then select Back up and create ZIP.
2. Save the SHA-256 digest in the export receipt. SceneTrove.zip includes a complete library snapshot with unselected records, local paths, saved covers and receipts. The ZIP is unencrypted. The migration.json manifest records the selection and omitted keys by source. SHA256SUMS.txt lists the internal digests. Keep all other originals, external libraries, models, working copies and projects separately.
3. Close the original library. At startup choose Migrate or restore, then Restore a library migration ZIP. Choose a trusted file and a new location. Compare the digest to the original receipt. Internal checksums alone cannot authenticate the sender.
4. Review LibraryData and Files in the recovered folder. Select the library, open it and grant access to sources again. If the original folder cannot be reconnected, link the relevant source under Files separately and check its identity. Old references may require review. The library keeps its ID. Only one copy can be writable at a time. Rebuild indexes after verifying the restored data.

One migration accepts 128 picks, 2,043 files including dependencies, a 256 MiB ZIP and a 4 MiB scope manifest. Space estimates include the catalog and its journals. For larger libraries keep an entire database backup and archive files separately in smaller batches. On interruption keep receipts and staging files for review.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Manual and daily backups** | Back up locally or to another location. Run daily backups after the first change, retain 1–90 copies or turn them off. Snapshots omit original media. | Back up library |
| **Upgrade and migration** | Verify a snapshot before upgrading formats 1–3 to format 4. Migrate a beta.15 library or backup to a new folder and review omissions, rights and sources. | Startup › Migrate or restore |
| **Library ZIP** | Package a full catalog snapshot and selected files. Check omitted items and SHA-256. ZIPs are unencrypted. Keep unselected originals separately. | Library exchange › Migration ZIP |
| **Independent recovery** | Restore a snapshot or migration ZIP to a new location. Verify it, approve sources again and rebuild indexes. Roll back with the matching program and pre-upgrade snapshot. | Startup › Migrate or restore |
