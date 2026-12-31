# MCP files, projects and jobs

## One file path or content

Select one revision with confirmed copying rights. In AI access review the pairing code and allowed groups. Choose either its local path or its file contents. No preset enables either grant. Check the file name, size and path before confirming. A client that learns the path might open it independently. An external client may send received data to a cloud service.

Use `file_plan` and `file_action` from `library_status` as `plan_id` and `action` for `read_approved_file` within five minutes. With `path` omit the part number. With `bytes` the response carries an embedded MCP resource of up to 256 KiB. Start with part 1 and follow `next_part` until it is null. Assemble in order, then verify the length and whole-file SHA-256. Retry the same part with the same plan. Discard incomplete content on expiry, disconnection, changed files or revocation. Embedded metadata may identify the file's origin. Prior disclosure cannot be reversed.

## Project plans

- Approve a fixed offline review or simulation on the desktop. Send `project_plan` from `library_status` as `plan_id`. Use `review_delivery` for the read-only plan or `simulate_delivery` for the explicitly approved trial. Results contain status and approved counts with `simulated=true` and `imported=false`. Retries do not repeat the action. Check uncertain results in Simulation history before continuing.

- Use `check_export` to review the original and known usage restrictions. It does not check a destination or the full dependency set. Confirm files and the destination on the desktop.

- Approve each archive or receipt on the desktop. Only that connection can use `host_exchange` with the returned plan and action. No paths or host commands are accepted. A files-ready response records delivery of files only. Use `get_asset` with `action=usage` for historical observations. Revoke access in SceneTrove to stop a client.

For an ordinary export, the desktop can approve copies of selected originals with or without dependencies. Review the entire list and destination before granting access. The client uses `host_exchange` with the returned action. Only the verification state and counts are returned. Changing the destination or adding members requires a new review.

Use the action returned for the plan. `archive`, `receipt`, `send`, `export_originals`, `export_bundle`.

The desktop chooses the receiving session, compares project codes and reviews the files. When `host_action=send` is present, call `host_exchange` with that connection’s `project_plan` as `plan_id` and `action=send`. The status `awaiting_host` indicates file delivery to the approved exchange folder. Check the outcome in the host. A client cannot confirm the native import, choose another destination or turn a disconnected send into a regular archive.

For a historical receipt the user selects the source revisions, paired client and report on the desktop. Verify the target and approve one recording. Read `project_plan` and `host_action` from `library_status`. If the action is `receipt`, pass the plan ID as `plan_id` with `action=receipt` to `host_exchange`. Repeat only the same approved request. Use `get_asset` with `action=usage` to read historical entries when all required inputs are visible. Neither a path nor an authorization to write the project is returned.

Review on-demand or whole-group scope, copying rights and the destination before approving a connected UE transfer. For a reopened project select every mesh entry and its matching reopened.json on the desktop before delegating `host_exchange` with `action=receipt`. Added and reused counts include dependencies. Replaying the same approved request preserves a single record per revision and operation. Use `get_asset` with `action=usage` for verified history, object labels and a shortened project digest. This does not grant project access.

## Model jobs

The user must grant all visible packs and separately enable model jobs. Call `model_jobs` with `action=status` first, then submit one action with the returned `plan_id` within two minutes. Supported actions are `pause`, `resume`, `cancel`, `rebuild` and `release`. Reusing the same plan for the same command retrieves its acknowledgement. Read status again to check completion. An idle release keeps index and model files. Reconnect and review permissions if access changes.

Only the desktop user can opt in to CPU lookup while one editor is open. Paired requests retain their own scopes. A client cannot turn this permission on, gain extra assets or trigger a deep review through it. Use name mode if a search returns busy.

## Migration and backup

- For one local migration, select items on the desktop. Verify the pairing code, select all packs and approve migration separately. The user selects the destination and confirms the full library snapshot, files and dependencies. Within five minutes pass `migration_plan` from `library_status` as the only argument `plan_id` to `create_migration_zip`. The client receives only the plan ID and verification state. Paths and selection changes are rejected. Retrying verifies the same output. Check receipts if the result is uncertain. Close the library and confirm restoration separately at startup.
- To allow one local backup, select every available pack on the desktop and approve the backup separately. Call `backup_library` without arguments. The snapshot includes all library records and stays in Backups. The tool returns only verification status. Retrying under the same approval checks the same copy. Use the desktop to choose a different folder, restore a copy or change retention.
