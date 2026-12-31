# MCP 整理、撤销与重试

按顺序预览、核对、确认并保存回执。操作号用来核对同一个请求。不要用不同操作号重复提交状态不明的写入。

## 单件标签与展示名

- 使用 `organize_asset` 时指定当前物件引用和新的 32 位小写十六进制 `request_id`。先用 `action=preview`，指定 `tag` 或 `display_name` 其中一个。核对后在五分钟内改为 `action=apply`，带上返回的 `plan_id`，其他参数不变。展示名不会修改磁盘文件名。
- 回答丢失时，用同一请求号、有效资产引用及 `action=status` 对账。重连时核实身份，**在桌面明确选择旧回执所属客户端并重新批准相同范围**，再取新的物件引用。新连接不会继承旧批准，未提交计划失效。用 `action=undo`、新请求号和 `undo_of` 指向已提交的请求号，只能撤销本人最近仍有效的编辑。后续修改会阻止旧撤销。

## 主包与公共字段

- 单独授权主包整理后，使用 `organize_pack` 和 `action=read` 查看指定修订的主包、标签及例外。建包使用 `change=create` 或 `directory`，在 `product` 中给出 `product` 名称和 `tags` 列表。可用 `members` 添加其他获准的资产和修订引用。公共字段用 `share`，移入及合包用 `assign` 或 `merge` 并提供目标成员的 `peer_id` 和 `peer_revision`。用 `exclude`、`include` 和 `tag` 管理例外，用 `undo` 撤回最近一次本人操作。
- 修改需用新 `request_id` 预览，再用同一输入和 `plan_id` 确认。预览给出总数和最多四个例子，长列表请在桌面核对。回执查询使用 `action=status`、原请求号及首个成员的当前引用。不能用包说明替代原件复制许可。

支持的变更为 `directory`、`share`、`create`、`assign`、`merge`、`dissolve`、`loose`、`follow`、`exclude`、`include`、`hide_description`、`show_description` 和 `undo`。成员最多另加 127 件。产品对象须有 product 与 tags。

## 选材篮与关联

- 单独授权后，用 `selection_basket` 的 `action=list` 读取当前连接可见的选材。每次修改使用新的 `request_id`，先 `action=preview`，核对数量后带相同输入和 `plan_id` 调用 `action=apply`。用相同输入和 `action=status` 对账。预览五分钟内有效。
- `change=add` 和 `remove` 需要本次连接的物件与修订引用。`clear` 只移出本次确认的可见成员。`undo` 通过 `undo_of` 指向本人的上次操作，后续变动会阻止撤回。另获 `save_collection` 后可用 `change=save` 和 `title` 在当前库保存获准成员。外库选材需要在桌面逐一批准。

- 桌面另行批准关联后，使用 `link_assets`，传入 `asset_id`、`revision`、`peer_id`、`peer_revision` 及本次 `request_id`。用 `relation=representation` 关联其他格式，用 `same` 确认同一物件。先 `action=preview`，再用相同参数和 `plan_id` 执行 `action=apply`。用相同输入及 `action=status` 查回执。撤回本人最近的决定时传新请求号、`relation=undo` 和原请求号 `undo_of`，先预览再提交。隐藏成员或修订变化会阻止不安全的修改。

关系可选　`representation`, `same`, `version`, `derived`, `prefer`, `decline`, `detach`, `undo`.

## 批量计划

- 预设和检查报告的导出单独勾选，核对全部分组、目标和内容后批准，使用与表格相同的 `exchange_metadata`。导出不会授予访问原件的权限。
- 词表影响整个资料库。请单独勾选一次词表操作，选择全部可见分组，并在桌面确认差异或导出位置。与下方的表格交换共用一次批准的调用方式。词表操作、表格交换和 ZIP 迁移分开授权。客户端无法增加路径、别名或执行次数。
- 授权后的 `library_status` 中 `application` 提供版本、运行方式、架构、运行库、资料库格式及公开更新状态。可单独委托一次诊断导出。先在桌面核对 JSON 和位置，再由该连接用 `metadata_plan` 执行。不会输出账户名、库编号、原件或私人路径。
- 委托表格交换时，在桌面选定物件和配对连接，选择 CSV 或 JSON 文件或导出位置，核对字段和差异并批准一次。该连接在五分钟内用 `library_status` 返回的 `metadata_plan` 作为 `plan_id` 调用 `exchange_metadata`。重试沿用同一编号。回执只含状态、计划编号、方向和件数。客户端不能另选文件、路径或对象。
