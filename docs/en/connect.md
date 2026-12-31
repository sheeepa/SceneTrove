# Connect and revoke MCP access

AI access starts disabled. The optional MCP server communicates through local standard input and output. External clients may forward approved content to other services. Review the recipient and data settings before pairing.

## Enable and pair

Open SceneTrove.Avalonia.exe with a separate library. Enable AI access. Copy the configuration from the panel into a local stdio client, or set its command to the adjacent SceneTrove.Mcp.exe without arguments. Both executables must be in the same directory.

1. Call `library_status`. A pending request returns `not_available` with an eight-character code. Within three minutes, match the code on the desktop and select the permitted packs. Review any cloud forwarding by your client.
2. Read access is the default. Approve thumbnails, edits, export checks, relationship changes, basket access, saving collections and a local backup separately. Leave the label blank for session-only receipts. Identical labels do not share access.
3. Call `library_status` again and refresh tool discovery. Grants last up to 30 minutes. Revoke one connection or disable access to end all connections. Closing SceneTrove ends access. Already disclosed information cannot be recalled.

## Configuration example

Replace the example command with the actual file beside the running desktop. Prefer the configuration copied from the desktop. Preserve unrelated client entries.

```json
{
  "mcpServers": {
    "scenetrove": {
      "command": "C:\\Applications\\SceneTrove\\App\\SceneTrove.Mcp.exe",
      "args": []
    }
  }
}
```

## Presets and one-time approvals

Use Read only, Organize, Delivery or Full access to prefill common permissions, then inspect individual choices. Model jobs, deep review, backups and one-time actions still require distinct approvals. The presets do not change the selected packs.

| Task | Trusted review | Available to the paired client |
|---|---|---|
| Search and inspect | Select libraries, reference image, preview and deep-review grants | The five compatible read tools cover the visible catalog. Inspect links and usage through `get_asset`. |
| Organize | Select allowed changes and review any batch plan | Discover asset, pack, relationship and basket tools. Use `exchange_metadata` only for the approved batch or report. |
| Deliver | Review assets, destination and operation | Check export eligibility, review or simulate a plan, prepare the selected archive or record a historical receipt. Host-side confirmation remains separate. |
| Index | Select verified components and scope | Use `model_jobs` to inspect, pause, resume, cancel, rebuild or release an idle worker. Components are chosen on the desktop. |
| Back up and move | Check the snapshot, source rights and destination | Execute a single approved backup or migration. Restore and renew grants on the desktop. |
| Permission | Approve each client, library, scope and action | Check `library_status`. A client cannot grant itself access. Disconnecting invalidates unused approvals. |

Discovery reflects the current grant. The desktop and client have different coverage. A full preset cannot authorize an unavailable command or replace human review. Revocation cannot retrieve data already sent to another program.

## Disconnect and verify

Revoke the connection or turn off all access in AI access. Then disconnect the local service from the client. A new request must not receive previously granted data. Remove the client configuration to disable it permanently. Minimizing or hiding to the tray keeps the session active.

## Controls and actions

| Feature | What you can do | Where to start |
| :--- | :--- | :--- |
| **Pairing and presets** · MCP | Off by default. Match a code, select packs and choose read-only, organization, delivery, full or custom permissions. Revoke one or all connections. | AI access › Connections |
| **Discovery and previews** · MCP | Discover available tools. Page through packs, assets, match evidence, dependencies and verified usage records. Grant thumbnails and matched views separately. | AI access › Scope |
| **Approved images and two-library search** · MCP | Approve a reference, deep search or a second library separately. Read-only comparison is scoped to approved packs, independently of desktop grants. | AI access › Reference / Compare |
| **Organization and selection** · MCP | Permit display names, tags, pack management, relationship decisions, basket edits and saving collections. Preview plans, check request status and undo supported changes. | AI access › Custom permissions |
| **Original access** · MCP | Grant the path or contents of a selected revision separately. A preview grant excludes originals. Revocation cannot withdraw data already shared. | AI access › Single approval |
| **Delegation and retry** · MCP | Approve specific sheet, vocabulary, report, diagnostic, backup, migration or delivery plans. Index tasks require all packs. Recheck identity after reconnection and reconcile prior requests. Clients cannot self-authorize or confirm host imports. | AI access / Task approvals |
