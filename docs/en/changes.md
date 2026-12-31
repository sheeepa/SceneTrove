# MCP edits, undo and retries

Preview the change, review it, apply and save the receipt. A request ID identifies the same intent. Reconcile uncertain writes before starting a new request.

## Tags and display names

- For `organize_asset`, pass both identifiers, a fresh 32-character lowercase hexadecimal `request_id`, `action=preview`, and either `tag` or `display_name`. Review the change. Within five minutes use `action=apply` and the returned `plan_id`, keeping other inputs unchanged. Display names leave filenames intact.
- After a lost reply use `action=status` with the original request ID and current asset reference. On reconnection, verify the client on the desktop, explicitly select the original receipt owner, approve the same scope and query for fresh references. Pending plans never survive a lost connection. For `action=undo`, supply a new request ID and the original one as `undo_of`. A later edit blocks undo.

## Product membership

- With product permission, call `organize_pack` with `action=read` and a listed asset ID and revision. Use `change=create` or `directory` with the product name and tags under `product`. Additional listed references go in `members`. Use `share` for shared fields, `assign` or `merge` with a target member's `peer_id` and `peer_revision`, and `exclude` or `include` with a tag for exceptions. Use `undo` for your latest decision.
- Preview with a new `request_id`, then apply the same input with `plan_id`. The preview shows the count and up to four examples. Check larger lists on the desktop. For status use `action=status`, the original request ID and the first member's current handles. Copy permission remains separate.

Changes include `directory`, `share`, `create`, `assign`, `merge`, `dissolve`, `loose`, `follow`, `exclude`, `include`, `hide_description`, `show_description` and `undo`. Up to 127 additional members. Supply product and tags inside the product object.

## Basket and relationships

- With basket permission, use `selection_basket` and `action=list` to see approved entries. For changes use a new `request_id` and `action=preview`. Confirm the visible count and send the same inputs with `action=apply` and `plan_id` within five minutes. To check a receipt, use the same request and `action=status`.
- The `add` and `remove` changes need the listed asset ID and revision. `change=clear` affects only reviewed visible entries. Use `change=undo` with `undo_of` for your previous change. A subsequent edit blocks undo. With separate `save_collection` permission, use `change=save` and `title` to save approved entries in the active library. Review each external library on the desktop.

- With separate relationship permission, call `link_assets` with `asset_id`, `revision`, `peer_id`, `peer_revision` and a new `request_id`. Use `relation=representation` for another format or `same` to confirm the same work. Send `action=preview`, then `action=apply` with the same inputs and `plan_id`. Check the same request with `action=status`. To undo your last decision, preview and apply `relation=undo` with a fresh request ID and the previous request as `undo_of`. Scope and revision checks apply to the affected group.

Available relations　`representation`, `same`, `version`, `derived`, `prefer`, `decline`, `detach`, `undo`.

## Batch plans

- Preset and report exports use a separate desktop approval for all groups, a fixed destination and `exchange_metadata`. They do not grant access to originals.
- A vocabulary operation affects the whole library. Select every group, request one vocabulary operation and review the differences or export location on the desktop. Use the same one-time call as for a sheet below. Approve vocabulary, sheet and ZIP operations separately. The client cannot add paths, aliases or extra changes.
- The `application` entry in an authorized `library_status` gives the build, mode, architecture, runtime, library format and public update status. For one diagnostic export, review the JSON and destination on the desktop before using `metadata_plan`. It contains no account name, library ID, original files or private paths.
- For a one-time exchange, select the items and paired connection on the desktop. Pick the CSV or JSON input or export location, check mapping and differences, then approve. Within five minutes the selected connection can pass `metadata_plan` from `library_status` as `plan_id` to `exchange_metadata`. Retry with the same ID. The receipt contains status, plan ID, direction and count only. The client cannot choose a different file, path or selection.
