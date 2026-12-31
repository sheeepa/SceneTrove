# Local data and privacy

## What SceneTrove reads

You choose the linked directories and files. SceneTrove reads selected assets, previews, format information and required companion files. Change detection checks the configured roots. Unlinking a source leaves originals in place. Cross-library searches read only the approved scope of the selected closed library.

## What stays on this computer

- SceneTrove / Studio / Basket.sqlite in application data stores ordered references, scope digests, receipts and approved client IDs and labels. It contains no images, source paths or session keys. References and operation history remain local after closure or revocation and need fresh access checks. Library backups exclude the shared basket.
- Catalog stores the inventory, thumbnails, revisions, corrections, tags, notes, selections, provenance, tasks and operation history. These may include filenames, local paths or confidential information.
- The first change of the day creates a local backup for that library. Seven are kept by default. Adjust or disable automatic backups in Back up library. Backups include source records and custom covers. Existing copies can retain them after a source is unlinked.
- Database backups in Backups, user-created archives and repair copies in RepairCopies have separate scopes. Back up external originals, models and working copies separately. Keep the old library during migration and review source permissions.
- Components and ModelsV1 store local components, configuration, approvals and derived indexes. Local processing can include names, confirmed titles, tags, aliases, categories, verified dimensions, previews and reference images. The index may retain names, accepted metadata and vectors. Protect it like the catalog. Reused components may stay in their existing locations. Captions and suggestions may describe asset contents.
- Collections, exports and processing can leave local paths, hashes, batch records and copies. Dragging or copying files exposes local file references to the recipient. The system clipboard may retain them. Check permissions and the recipient's handling of that data.
- Preferences live in UserData/Settings under the current account’s local application data for installed builds, or beside App in the portable edition. Review the contents of exports, backups and folders before sharing them.

A migration ZIP includes the entire catalog and local paths, plus the originals and dependencies confirmed for copying. The file is unencrypted. Keep it in trusted storage. Migration requires separate approval. The external client cannot choose a destination or retrieve the archive or originals through this action. Restore keeps source access, clients, model permissions and pending actions disabled.

Vocabulary JSON may include personal category names, tags, library aliases and label colors. Usage counts, individual aliases and former paths stay local. Backups preserve vocabulary history and the latest undo state.

CSV and JSON metadata exports are plain text at a local destination you choose. They can include original names, library and asset IDs, revisions, tags, aliases, custom fields and private notes. Review and remove sensitive content before sharing. A delegated exchange receipt omits files, paths and table contents.

Offline trials use Delivery.sqlite in app settings for simulated target labels, virtual mappings, revision IDs, operation IDs, content digests and simulated results. No originals or reusable approval are stored there. Exiting does not connect to any host. Report JSON may include names, revision IDs and measurements. Review virtual paths before sharing an offline plan.

## AI access

The scene reader receives the selected file and approved companion bytes, without a library or project location. Interactive viewing stays local. You choose when to save a cover.

Model inference runs locally. The application does not automatically download models, use a cloud inference service, upload diagnostics or perform automatic updates. MCP is off by default and starts with read access only. Each connection needs a matching pairing code and your approval for selected packs. Thumbnails, tag and title edits with undo, relationship changes, basket access, collection writes, export preflight and one local backup require separate approval. The client receives no backup files. The library retains request IDs, client identities, optional labels and input digests for committed changes. Labels alone grant no access. Preflight discloses neither paths nor files. Local delivery records include target identity digests, status and receipt references. Keep these until pending transfers have been reconciled. Revoke access or close the session to end a connection.

Approved clients can receive search results, asset names and known attributes. A client may retain this information or send prompts, results and images to a cloud service. Revocation cannot retrieve data already disclosed. Review client agreements, asset licenses and the external client’s data practices before granting access.

## Projects and connection data

A reference approved in the desktop stays in the current connection and is not sent to the client. Historical usage responses omit local project paths. Archives include selected originals, relative names, library and revision identifiers, rights digests and checksums. The dedicated Blender file and adjacent .blend.scenetrove folder can contain source copies, object names, identifiers, receipts and hashes. Recording a reopen receipt reads the selected report and corresponding local file, then records a historical use in the library. Review them before sharing. Removing the application leaves these files in place.

The project-local adapter records the target path, operation and session identifiers, input revisions, permission and file digests under Saved/SceneTrove. A new session checks the objects before creating the reopen report. An explicitly requested return preserves copies of the mesh, material and texture. Protect these files with the project. The library records a project identity digest and historical usage. Reconnecting cannot restore a prior approval.

Only a separate, time-limited grant for one selected revision can disclose a local path or file content to a paired client. A path may identify a user or project. The recipient may have its own system access to that location. A file can contain sensitive metadata. Review copying rights and trust the recipient before sharing. An external client may forward data to a cloud service. Revoking access blocks further requests but cannot retrieve path information or file data already delivered.

Each session records a project filename, host version and capabilities, a session ID, a project identity digest and a live lock in the selected local folder. A send leaves a copy of the approved files and permission digests. Use a private location. Disconnecting releases the lock and keeps the archive. A displayed code helps you compare endpoints. Access still depends on local filesystem permissions.

A native transfer can carry virtual package names, classes, dependencies, required modules, selection scope and content digests. Saved/SceneTrove in the project holds target paths, intents, package ownership, restart records and copies explicitly returned for collection. Store them locally in a trusted location. Disconnecting or revoking access cannot recall copies already made.

An opt-in CPU lookup alongside UE checks process identity and start time in memory, available memory and compilation activity. This check does not read project content or store the editor command line. Revoke access in Offline models or close the library.

Background mode keeps the library open. Existing MCP grants retain their scope and expiry. Revoke unnecessary permissions before leaving a shared PC, or quit and let pending work settle. Hiding in the tray does not enable automatic startup or install a service.
