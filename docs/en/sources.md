# Link, collect and reconnect

| Operation | File location | Maintenance |
| --- | --- | --- |
| Link folder | Originals stay in their existing folder | Keep it available. Approved records may remain visible offline but originals cannot be retrieved |
| Collect files | Verified copies go to a separate local location | Keep the original archives and back up the managed copies separately |
| Open library | Reopen existing LibraryData | Use the library picker rather than linking its contents |

## Link in place and rescan

Choose Link folder, review the path and scope, then approve. Track discovery in Sources & tasks. Keep linked roots independent of the library and each other. A linked parent blocks a second link to a child. Only watched roots can detect changes automatically. Rescan after changes when needed.

## Collect independent copies

1. Drop one or more files, folders or a ZIP into the gallery. You can also choose Collect files (Ctrl+O) or More → Collect folders. Link folder registers files in place. Collect makes a new copy at the location you select. Choose a separate local parent outside sources, projects and libraries. Keep an extra 80 GiB free.
2. Review bytes, duplicates, conflicting names and skipped items. Changing the folder name requires another review. The new copy becomes a source after verification. Search by filename with Ctrl+F and Enter. Check All files for supporting items. Keep the original directories and archives separately.

Each batch accepts up to 128 selections, 2,048 files and 30 GiB. ZIP support is limited to unencrypted, single-volume classic ZIP archives up to 256 MiB, 2,048 entries and 512 MiB expanded, with a 250× ratio limit per entry. Links, traversal, case collisions, split archives and ZIP64 are rejected. Non-asset files are skipped. An archive, a database backup and an ordinary export serve different purposes.

## Offline sources

When a source goes offline, cached records can remain visible. Reconnect the original location, enable the source again and scan it before retrieving or delivering originals. A different folder at the same path does not establish source identity. Keep the original export if you chose to link to it.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Create and reopen** | Create a library in its own folder, reopen an existing one and recall its location. Each library has a single writer. | Startup › New or open library |
| **Link in place** | Keep originals where they are. Discover packs, build previews and search registered items while scanning continues. | Link folder |
| **Folder and ZIP intake** | Pick or drop files, folders or ZIPs. Check size, free space, identical content, conflicts and skips. Rename the destination and verify each copy before registration. | Collect files or folders · Ctrl+O |
| **Gallery and folders** | Browse packs, source folders, all items, favorites and supporting project files. Go forward or back, refresh and resize thumbnails. | Sidebar · F5 |
| **Selection and details** | Click to select, double-click or press Enter for details. Use arrows, Ctrl, Shift or multi-select. Select all loaded items or clear the selection. | Gallery › Details |
| **Originals and clipboard** | Reveal a file, choose an application or use the default viewer. Drag or copy originals, or copy just a name, path, preview or technical JSON. | More › Open and copy · Ctrl+C |
| **Source availability** | Rescan, pause, resume and opt into change detection. Search approved offline records, view cached thumbnails and edit tags. Verify the original media before retrieval. | Sources and tasks |
| **Unlink and restore** | Revoke offline access or unlink a folder. Review affected files, favorites and plans before removing or restoring a source registration. Keep originals and selections. | Sources and tasks / Library exchange |
