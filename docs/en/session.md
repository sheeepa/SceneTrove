# Connected delivery and receipts

Prepare a separate test environment using the [UE](unreal.md) or [Blender](blender.md) guide.

## Send to a connected project

1. Create a private local exchange folder outside your library, source files and projects. Avoid shared drives, synchronized folders and locations writable by others.
2. In the new dedicated UE project use `SceneTrove.Connect`. In Blender save the dedicated asset file and choose File → Import → Connect to SceneTrove. Select the folder and check the project name and code. Connecting only advertises the current session and supported inputs.
3. Select the revisions in SceneTrove. In Project delivery and history choose Send to a connected project, then select the same folder. Check the host, version, project and eight-character code. Explicitly select the destination when several projects are available.
4. Verify the files and confirm sending. In UE drag the manifest from the pending-dialog handle to the Content Browser root, or select SceneTroveArchive.json with `SceneTrove.Receive`. In Blender use File → Import → SceneTrove. Review the transfer in the host within five minutes. Import requires separate confirmation. No instance is placed in a scene.
5. Close the project, use `SceneTrove.Disconnect` in UE or choose Disconnect SceneTrove in Blender to end the session. A broken connection never redirects content to another project. Keep the archive and receipts. Reconcile any uncertain operation before starting a new one. Disconnection cannot retrieve earlier copies.

## Reconcile an interruption

Close the sender and keep the archive, operation IDs, project and receipts together. Check for pending saves. An intent alone does not establish a completed UE import. Keep incomplete operations for inspection. Retain the Blender file with its adjacent receipt folder. Preserve changed, reused and referenced resources. Restore the pre-import project backup to a separate location. Library recovery leaves the host untouched.

If the receiver closes, expires or changes project, check the original operation ID, project file, saved record and digests. Keep the original exchange folder. Never transplant a manifest into a new connection or repeat an unverified batch. Collect only completed Returned/Content folders. Preserve partial Returning directories for inspection. Compare the full mount and digest for duplicate names. Use the matching version to reconcile a transfer unknown to an earlier build.

## Controls for both plug-ins

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **UE static assets** · Unreal | Receive a single-slot static FBX and PNG, save mesh, material and texture, locate in Content Browser, reopen, verify and return the selected mesh with files. | UE 5.9.0 · Receive / Verify / Return |
| **UE native packages** · Unreal | Transfer supported static meshes, materials and Texture2D dependencies or the source group. Preserve mounts, check conflicts and reuse, and return selected meshes in batches. | Unreal Content Browser |
| **Blender round trips** · Blender | Receive a static single-mesh GLB or PNG, save asset data blocks, reopen, verify, locate, reuse and return selections. Withdraw only untouched, unreferenced additions from this batch. | Blender 5.2.3 LTS add-on |
