# Troubleshooting and FAQ

> For any write to files, libraries or projects, stop duplicate operations and retain the source, destination and original receipt.

## Restore safely

Stop new work and preserve operation IDs, files, projects and receipts. Resolve pending external writes before closing the app. Disable AI client access and stop indexing. Keep an independent, readable backup made before upgrading. Keep the old application and its matching data together.

- Check the installer and ZIP against SHA256SUMS.txt. Check the common payload against Payload.sha256. Keep the portable marker with its own edition. These hashes cannot authenticate the publisher.
- After a failed update, retain both directories. Extract the complete verified ZIP into an empty directory and try a new test library first. Do not remove lock files or change a library ID to force a second writer.
- Restore a complete snapshot into a new location and check covers, attachments and selection records. Approve clients again. Keep a backup before migrating formats 1–3 to 4. Never downgrade a live library in place.
- A library backup does not include every source. Restore selected originals and dependencies from a verified migration ZIP or reconnect the original storage. Treat unavailable sources as offline until verified.
- Disable optional inference to search by name and attributes. Switch back only to an authorized, compatible index. Rebuild derived data when necessary.
- If a delivery response is lost, verify the original operation, project and objects. Keep project files and companion receipts together. Preserve reused and changed objects. Restoring the library cannot undo external work.
- To return to an earlier candidate, open its matching library or restore its pre-upgrade backup independently. Keep the newer data available for reconciliation.

## Frequently asked questions

### Windows shows an unknown publisher. What should I do?

**Unsigned release.** Windows may show an unknown publisher or block the app. Verify the version and SHA-256 against a trusted release digest. A hash checks file contents only. It cannot identify the publisher. Keep Windows protections on. Stop if the source is uncertain or Windows blocks the file.

### Where is my library after an upgrade?

**Fresh installation.** Coming from Shijing? Finish pending work, exit and back up the catalog, originals and projects separately. You can uninstall the old app in Windows Installed apps before installing SceneTrove. Extract portable builds to a new folder. Create a new library, relink originals, set up models and authorize MCP again. Catalogs, tags, indexes, settings and editor receipts do not transfer automatically. Keep old projects separate. Never rename a library marker to force it open. To roll back, use the matching old app and backup.

### Do I need AI? Why are results missing?

Names, confirmed tags, attributes, checks and original export work without a model. Check your source, scope and filters. Smart mode requires the verified offline component and a compatible index in each library. Similarity can miss the target or show another object.

### Why is there only a cover, or a different material?

Check the source drive and dependencies. A static viewer cannot reproduce every material, animation, compression extension or native project format. Confirm the final appearance in the original application.

### How do I turn off integrations?

Disable the model and release idle workers in Offline models. Check for shared directories before removing anything. Revoke access in the desktop and remove the SceneTrove command from the client. Disconnect host adapters, preserve projects and receipts, then disable the adapter in its own project.

### Can I send again after an interrupted transfer?

Reconcile the original operation ID with saved objects and receipts first. Preserve uncertain or reused assets. A library rollback cannot undo changes already saved in a project.

## Prepare a useful report

Open More → Version and recovery. Verify the build and layout. Preview diagnostic JSON before exporting. Record steps, file format, expected and observed results. Remove personal names, private paths, project names, pairing codes, assets and grants before sharing. Do not publish raw logs, projects, models or the catalog.
