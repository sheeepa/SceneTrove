# MCP 工具参考

本版定义 24 个工具。初始发现列出五项读取工具，实际内容仍按授权提供。其他工具根据当前权限与计划动态出现。批准或撤权后重新调用 `tools/list`。三种工程计划工具按批准类型择一出现。

以下为 `tools/call` 的 `arguments` 字段。问号表示在基础结构中可省略，发起具体动作时可能必填。发送时去掉问号。空对象写作 `{}`。未知字段、空值和重复键不能使用。标识符均用当前连接签发的引用，客户端新建的请求号为 32 位小写十六进制字符串。

## 基本读取

| 工具 | 参数 | 用途与约束 |
|---|---|---|
| `library_status` | `{}` | 读取授权、可用模式、覆盖范围与计划号，核对配对状态。 |
| `list_packs` | `cursor?` · `limit?` | 分页列出当前获准资产包。 |
| `search_assets` | `query` · `mode?` · `project_id?` · `pack_ids?` · `kind?` · `max_width_mm?` · `max_height_mm?` · `main_color?` · `file_format?` · `without?` · `action?` · `asset_id?` · `revision?` · `cursor?` · `limit?` | 返回匹配与待核项。精确参数和动作见检索页。 |
| `get_asset` | `asset_id` · `revision` · `action?` | 读取已列出的修订。links 查关系，usage 查已核实的历史。 |
| `get_preview` | `asset_id` · `revision` · `view_id?` | 另批缩略图。返回单张 PNG，最长边 512 像素、最大 512 KiB。 |

## 整理与选材

| 工具 | 参数 | 用途与约束 |
|---|---|---|
| `selection_basket` | `action` · `change?` · `title?` · `asset_id?` · `revision?` · `request_id?` · `plan_id?` · `undo_of?` · `cursor?` · `limit?` | 列出可见成员或核对选材变更，保存集合需另批。 |
| `link_assets` | `action` · `asset_id` · `revision` · `peer_id` · `peer_revision` · `request_id` · `relation` · `plan_id?` · `undo_of?` | 确认两件修订的关系，或撤销本人最近的有效决定。 |
| `organize_pack` | `action` · `asset_id` · `revision` · `request_id?` · `plan_id?` · `change?` · `peer_id?` · `peer_revision?` · `tag?` · `members?` · `product?` | 查看或修改主包、公共资料与例外。 |
| `organize_asset` | `action` · `asset_id` · `revision` · `request_id` · `tag?` · `display_name?` · `plan_id?` · `undo_of?` | 预览、提交或撤回一件资产的标签或展示名变更。 |

## 按授权执行

| 工具 | 参数 | 用途与约束 |
|---|---|---|
| `check_export` | `asset_id` · `revision` | 只检查原件取回条件，不写文件。 |
| `review_delivery` | `plan_id` | 复核桌面绑定的离线交付计划。 |
| `simulate_delivery` | `plan_id` | 仅演练。返回模拟状态，不写工程。 |
| `host_exchange` | `plan_id` · `action` | 按桌面批准发送、归档、导出或登记回执。 |
| `exchange_metadata` | `plan_id` | 执行已核准的表格、词表、预设、报告或诊断计划。 |
| `read_approved_file` | `plan_id` · `action` · `part?` | 单独批准的单件路径或二进制分段。 |
| `backup_library` | `{}` | 按一次授权核实本库快照。 |
| `create_migration_zip` | `plan_id` | 按批准的选择与目标生成本地迁移包。 |
| `model_jobs` | `action` · `plan_id?` | 查询、暂停、恢复、取消、重建或释放空闲推理进程。 |

## 返回值

普通成功结果在 `structuredContent` 中返回 JSON 对象，同时附文本。缩略图通过图片内容返回。获准文件的二进制分段使用内嵌资源并附结构化信息。工具错误可检查 `isError`、`error` 与 `message`。无效的协议请求还可能导致连接结束。

[检索与分页](queries.md) · [整理与重试](changes.md) · [文件与任务授权](grants.md) · [错误码](errors.md)


## 业务工具与 UE 工程范围

共 24 个工具，按授权动态发现。用 `tools/list` 读取当前操作、字段和成员数量限制。工具可见性随授权变化。操作执行时会再次核对客户端、资料库、资产包和修订。

| 工具 | 用途 |
|---|---|
| `studio_query` | 查看业务数据与任务状态 |
| `studio_edit` | 执行已授权的整理和编辑操作 |
| `studio_view` | 使用已批准的预览与查看功能 |
| `studio_manage` | 管理操作还需满足完整范围等前提 |
| `workspace_request` | 用 request 提交桌面请求，用 status 查询同一 request_id。高风险和权限变更由用户处理 |
| `studio_ue` | 单独授权连接工程范围和双向定位。授权范围内的常规定位可直接执行 |

先在桌面连接 UE，向受信客户端单独授予 UE 定位权限。用 `studio_ue` 的 `ue_projects` 获取当前连接的 `project_id`。调用 `search_assets` 时传 `query` 和 `project_id`，翻页保留同一范围。不与 across 混用，不能传磁盘路径。客户端只能查到工程与获准包的交集。

用 `studio_ue` 的 `ue_locate` 在 UE 选中同一工程的 1–24 个结果。用 `ue_show` 和 `ue_pack` 在拾景显示一个资产或所属包。三者均传 `options.id`（工程引用）、`members`（每项含 asset_id 和 revision）及新的 32 位小写十六进制 `request_id`。同一调用重试时保持参数与请求号不变。断开后重新连接并获取引用，不能沿用旧游标。
