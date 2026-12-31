# Backups, restore and format upgrades

> Back up catalog records, original files and host projects separately. Restore to an empty location and verify records, files and references before retiring any older copy.

## Identify the source first

SceneTrove libraries, supported earlier schemas and beta.15 migration inputs have separate checks. A Shijing preview catalog is not adopted automatically. If the app does not recognize a format, keep its original software, library and backup. Never edit a marker or database to force it open.

## Backup and rollback

When only a source drive goes offline, authorized records show **Offline** and the last check time. You can search, edit tags and view available thumbnails. Reconnect the original drive in Sources and tasks before retrieving files. Revoke offline access to hide those records. If the library itself is disconnected, reconnect it first.

Choose **Back up library** to create a snapshot in Backups or a separate local folder. Keep the whole backup folder together. It covers catalog decisions, custom covers and any migration receipt. Older backups may cover less.

The first change of the day triggers a backup in Backups / Daily. SceneTrove keeps seven by default. Change the automatic backup setting to retain 1 to 90 copies or turn it off. Manual copies are kept separately. Failed snapshots leave previous copies in place. Altered or busy backup sets are skipped.

Back up originals, managed copies, model files and host projects separately. Database recovery does not undo external file changes.

Close beta.15 before importing. Prefer its backup function. From the opening screen choose Migrate or restore and select the old LibraryData or an individual backup. Never move journal files or copy an active database. Select only verified roots and a new location. Check the migration receipt and unresolved records, then rebuild indexes.

Restore into a separate location. Approve sources again after recovery. To roll back, stop jobs and close the new app, keep the new library and receipts and reopen the old library with its original app. Do not point old software at a new library. Before removing a program folder, verify that LibraryData and all managed files are safely backed up elsewhere. No existing Unreal project is modified and no plug-in is installed into a project automatically.

## Upgrade saved metadata

This build uses library format 4. When opening a format 1–3 library, choose Back up and upgrade. SceneTrove first verifies a snapshot in a separate folder under Backups, even if daily backups are off. Cancelling or a failed backup leaves the earlier schema in place. After upgrading, use the new version. To return to the earlier version, close this app and restore the pre-upgrade snapshot to a separate location in the earlier app. Keep later edits separately.

## Verify a restore

1. Compare packs, favorites, scene plans and manual edits.
2. Approve the required sources again and check original paths and revisions.
3. Retrieve a copy from a verified source. Restore missing dependencies separately.
4. Verify models and rebuild indexes. Check editor receipts independently.
