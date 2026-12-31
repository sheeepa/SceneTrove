# MCP errors and recovery

Check `isError` and the structured response. For an unknown tool, refresh `library_status` and discover tools on the same connection. Pair again if the connection ended.

## Error codes

| Code | Recovery |
|---|---|
| `library_not_ready` | Open the matching desktop library and enable AI access. |
| `not_available` | Match the pairing code if present. Otherwise verify permissions, scope and revisions. |
| `stale_snapshot` | Search again for new handles and cursors. Review the plan again. |
| `operation_mismatch` | The request ID is bound to other input. Reconcile the original operation before another write. |
| `no_changes` | Check whether the tag already exists. No repeated commit is needed. |
| `model_unavailable` | Switch to name mode and check component, grant and index. |
| `host_disconnected` | Keep the operation ID and receipts. Verify editor state before reconnecting. |
| `invalid_input` | Check fields, types, byte limits, action combinations and scope. Remove unknown and null fields. |
| `no_preview` | Check revision, preview availability and authorization for all inputs. |
| `preview_too_large` | The preview exceeds its limit. Inspect locally instead of requesting the original. |
| `cancelled` | Request cancelled. If it could have written data, check the receipt before retrying. |
| `timeout` | Check status first. Reconcile using the original ID and input. |
| `busy` | Wait for active work or compilation to finish. Use name mode if needed. |
| `failed` | Stop automatic retries. Record the error, version and reproduction steps without sensitive data. |

For `stale_snapshot` refresh the scope and revision. For `operation_mismatch` verify the original request parameters. For `library_not_ready` check the desktop edition and access switch. Disable access before rollback. Keep the new library and receipts and reopen the old library with its matching application.
