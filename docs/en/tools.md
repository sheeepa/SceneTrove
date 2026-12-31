# MCP tool reference

The server defines 18 tools. Initial discovery lists five read tools. Grants still control their results. Other tools appear according to current permissions and plans. Refresh `tools/list` after changes. Only one of the three project-plan tools appears for a given approval.

These are `arguments` for `tools/call`. A question mark denotes a schema-optional field that an action may still require. Omit the question mark when sending. Use `{}` for no arguments. Avoid unknown fields, nulls and duplicate keys. Use handles issued to this connection and generate new request IDs as 32 lowercase hexadecimal characters.

## Base reads

| Tool | Parameters | Scope |
|---|---|---|
| `library_status` | `{}` | Read grants, modes, index coverage and plan handles. Check pairing state. |
| `list_packs` | `cursor?` · `limit?` | Page through approved packs. |
| `search_assets` | `query` · `mode?` · `pack_ids?` · `kind?` · `max_width_mm?` · `max_height_mm?` · `main_color?` · `file_format?` · `without?` · `action?` · `asset_id?` · `revision?` · `cursor?` · `limit?` | Return matches and review items. See the query page for actions and filters. |
| `get_asset` | `asset_id` · `revision` · `action?` | Read a listed revision. Use links for dependencies or usage for confirmed history. |
| `get_preview` | `asset_id` · `revision` · `view_id?` | Requires preview permission. Returns one PNG up to 512 px per side and 512 KiB. |

## Organization and selection

| Tool | Parameters | Scope |
|---|---|---|
| `selection_basket` | `action` · `change?` · `title?` · `asset_id?` · `revision?` · `request_id?` · `plan_id?` · `undo_of?` · `cursor?` · `limit?` | List permitted entries or manage a change. Saving a collection requires separate permission. |
| `link_assets` | `action` · `asset_id` · `revision` · `peer_id` · `peer_revision` · `request_id` · `relation` · `plan_id?` · `undo_of?` | Confirm relationships between revisions or reverse an eligible decision. |
| `organize_pack` | `action` · `asset_id` · `revision` · `request_id?` · `plan_id?` · `change?` · `peer_id?` · `peer_revision?` · `tag?` · `members?` · `product?` | Inspect or edit product membership, shared fields and exceptions. |
| `organize_asset` | `action` · `asset_id` · `revision` · `request_id` · `tag?` · `display_name?` · `plan_id?` · `undo_of?` | Preview, apply or undo one tag or display name edit. |

## Approved operations

| Tool | Parameters | Scope |
|---|---|---|
| `check_export` | `asset_id` · `revision` | Check retrieval eligibility without writing a file. |
| `review_delivery` | `plan_id` | Review a fixed desktop delivery plan. |
| `simulate_delivery` | `plan_id` | Simulate the approved plan. No project write. |
| `host_exchange` | `plan_id` · `action` | Send files, create an archive, export or record a receipt as approved. |
| `exchange_metadata` | `plan_id` | Execute an approved sheet, vocabulary, preset, report or diagnostic plan. |
| `read_approved_file` | `plan_id` · `action` · `part?` | Return the separately approved path or binary parts of one revision. |
| `backup_library` | `{}` | Verify a local library snapshot under one approval. |
| `create_migration_zip` | `plan_id` | Create the local migration using the approved selection and destination. |
| `model_jobs` | `action` · `plan_id?` | Inspect, pause, resume, cancel, rebuild or release idle workers. |

## Responses

Ordinary successful calls return a JSON object in `structuredContent` with a text representation. Previews return image content. Approved file parts use an embedded resource and structured metadata. Check `isError`, `error` and `message` for tool failures. Malformed protocol messages can end a session.

[Search and paging](queries.md) · [Edits and retries](changes.md) · [Files and tasks](grants.md) · [Errors](errors.md)
