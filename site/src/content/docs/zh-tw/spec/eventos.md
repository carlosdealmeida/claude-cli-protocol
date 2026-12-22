---
title: 事件
description: 讀取器產生的事件一覽——每個事件來自哪一行、有哪些欄位，以及哪些沒有任何錄製涵蓋。
---

:::note
本頁由 AI 翻譯，尚未經母語人士審閱。術語見 [docs/i18n/glossary.md](https://github.com/carlosdealmeida/claude-cli-protocol/blob/master/docs/i18n/glossary.md)。
:::

讀取器把每一行轉換為零個、一個或多個有型別的事件。本頁是它們的參考：名稱、來源行與欄位。**名稱採用預期
結果格式中的名稱**（見 [Fixtures](../fixtures/#預期結果)），使用 `snake_case`，而不是串流中的名稱：
`system/init` 行的 `cwd` 是 `session_started` 的 `working_directory`。其他語言的程式庫可以為自己的型別取別的
名稱，但它產生的預期結果使用這些名稱。

適用於所有事件的規則：

- **欄位集合是固定的。** 沒有值的欄位為 `null`；它不會消失。
- **原樣傳遞的值**（`tool_use` 與 `permission_requested` 的 `input`、`suggestions`、`tool_use_result`
  以及 `control_acknowledged` 的 `response`）依 `claude` 送出的原樣保留，使用它的鍵名。
- **即時讀取器與檔案讀取器。** 「stdout」指 `claude -p` 各行的讀取器；「對話記錄」指對話記錄（`.jsonl`）
  的讀取器。有些事件兩者都會產生。「來源」一欄說明這一行實際出現在哪裡：工作、掛鉤、`api_retry`、
  `thinking_tokens`、`commands_changed`、`bridge_state` 與 `local_command` 的 `system` 行由兩個讀取器的
  同一段程式碼讀取，對話記錄中有這些行時同樣會產生事件。`init`、`status`、`per_turn_effort_changed`、
  `model_refusal_fallback` 與 `peer_message_hold` 只出現在 stdout 中。

## 工作階段與一輪對話

| 事件 | 來源 | 欄位 |
|---|---|---|
| `session_started` | stdout：`system/init` | `session_id`, `model`, `working_directory`, `permission_mode`, `claude_version`, `terminal_commands`, `fast_mode_state`, `ultrathink_available` |
| `status_changed` | stdout：`system/status` | `status`, `permission_mode` |
| `turn_completed` | stdout：`result` | `subtype`, `is_error`, `duration_ms`, `cost_usd`, `input_tokens`, `output_tokens`, `api_duration_ms`, `error_message`, `fast_mode_state` |
| `system_notice` | stdout 與對話記錄：`system/compact_boundary`、`system/api_retry` | `subtype`, `trigger`, `pre_tokens`, `post_tokens`, `error_message` |
| `informational` | stdout：`system/informational` | `level`, `text` |
| `thinking_tokens` | stdout：`system/thinking_tokens` | `estimated_tokens` |
| `prompt_cache_used` | stdout 與對話記錄：主對話中 `assistant` 行的 `usage` | `ttl`, `at` |

- `turn_completed.input_tokens` 是 `input_tokens`、`cache_creation_input_tokens` 與
  `cache_read_input_tokens` 的總和。`cost_usd` 即 `total_cost_usd`。
- `prompt_cache_used.ttl` 為 1 小時或 5 分鐘，取決於 `cache_creation`（`ephemeral_1h_input_tokens` 或
  `ephemeral_5m_input_tokens`）；回覆只讀取了快取時為 `null`。
- `informational.level` 為 `info`、`warning` 或 `error`（行中未說明時為 `info`）。攔下提示的掛鉤會送出
  `warning`（`hook-blocked` 情境）。

## 正在抵達的回覆

| 事件 | 來源 | 欄位 |
|---|---|---|
| `message_started` | stdout：`stream_event` / `message_start` | `message_id`, `parent_tool_use_id` |
| `block_started` | stdout：`stream_event` / `content_block_start` | `message_id`, `index`, `parent_tool_use_id`, `block` |
| `block_delta` | stdout：`stream_event` / `content_block_delta` | `message_id`, `index`, `parent_tool_use_id`, `kind`, `text`, `estimated_tokens` |
| `block_stopped` | stdout：`stream_event` / `content_block_stop` | `message_id`, `index`, `parent_tool_use_id` |

- 後三者的 `message_id` 是同一 `parent_tool_use_id` 下最後一個 `message_start` 的 id；若還沒有，則為空。
- `block_delta.kind` 為 `text`、`thinking` 或 `input_json`。
- `tool_use` 的 `block_started` 中，`block` 的 `input` 為空（`{}`）。
- 讀取器不讀取的區塊不會產生 `block_started`：不是 advisor 的 `server_tool_use`（例如網頁搜尋）就是這種情況。
  同一 `index` 的 `block_delta` 與 `block_stopped` 照樣產生，所以使用端要忽略那些沒有看到開始的 `index` 的事件。
- advisor 的呼叫沒有引數：在 `advisor_use` 的 `block_started` 之後，是一個 `kind` 為 `input_json`、`text`
  為空的 `block_delta`。結論在 `advisor_result` 的 `block_started` 中一次給齊，沒有 delta。

## 訊息

| 事件 | 來源 | 欄位 |
|---|---|---|
| `assistant_block` | stdout 與對話記錄：`assistant`，每個區塊一個 | `message_id`, `parent_tool_use_id`, `block`, `timestamp`, `thinking_duration_ms`, `uuid`, `supersedes`, `is_synthetic` |
| `user_block` | stdout 與對話記錄：`user`（以及對話記錄中 `queued_command` 的 `attachment`） | `parent_tool_use_id`, `block`, `tool_use_result`, `is_meta`, `is_compact_summary`, `timestamp`, `images`, `is_synthetic`, `origin`, `uuid`, `is_queued_command`, `context` |
| `command_echo` | 對話記錄：`user` 行中的 `<command-name>` 文字 | `name`, `arguments` |
| `command_output` | stdout 與對話記錄：`<local-command-stdout>` 文字；`system/local_command` | `text` |

- 當 `message.model` 為 `<synthetic>` 時，`assistant_block.is_synthetic` 為真。
- `assistant_block.supersedes` 是這一行所取代的各行的 `uuid`（`claude` 捨棄後重新寫出的回覆）。
- `user_block.origin` 說明訊息來自哪裡：`kind`（`human`、`peer`、`channel`、`task-notification`、
  `coordinator`、`plugin`……）、`name`、`sender_task_id` 與 `subkind`。
- `user_block.context` 是 IDE 在文字之前送出的上下文區塊：終端機的輸出、瀏覽器分頁、瀏覽器指示或編輯器中的
  選取範圍。每個區塊有 `kind`（`terminal`、`browser-tab`、`browser-instructions` 或 `selection`）、
  `subject` 與 `content`。讀取器會把這些區塊從文字中取出，所以它們只出現在這裡。沒有任何錄製帶有這樣的區塊：
  在所有錄製中這份清單都是空的。規則見 [IDE 的上下文區塊](#ide-的上下文區塊)。
- `command_echo.name` 不含斜線。

### 區塊

`block` 欄位是一個帶有 `kind` 與該區塊欄位的物件：

| `kind` | 欄位 |
|---|---|
| `text` | `text` |
| `thinking` | `text` |
| `tool_use` | `id`, `name`, `input` |
| `tool_result` | `tool_use_id`, `text`, `is_error`, `non_execution_kind`, `images`, `parts` |
| `image` | `media_type`, `data` |
| `advisor_use` | `id` |
| `advisor_result` | `tool_use_id`, `outcome`, `text`, `error_code` |

`tool_result` 的 `text` 以 `\n` 串接 `content` 中的文字區塊。圖片的 `data` 在預期結果中寫作
`{"length": …, "sha256": …}`，而不是完整內容。

最後兩種屬於 advisor，它是一個伺服器端工具（情境 `advisor`）。`advisor_use` 是呼叫：一個名為 `advisor` 的
`server_tool_use` 區塊。`advisor_result` 是評審結論，也就是 `advisor_tool_result` 區塊，它出現在助理的訊息中，
而不是 `user` 行中。`outcome` 為 `reviewed`、`declined`（結論的 `stop_reason` 為 `refusal`）或
`unavailable`（帶 `error_code`）。當結論是加密的或沒有傳回時，`text` 為 `null`。

### IDE 的上下文區塊

讀取器在使用者自己寫的訊息中尋找這些區塊：沒有 `origin`、或 `origin.kind` 為 `human` 的 `user` 行，其
`content` 有兩個項目以上，並且以一個文字項目結尾。最後這個項目就是訊息。如果它是空白的，或者是一個命令
（`<command-name>`），就什麼都不取出。否則，在它之前的每個文字項目，只要符合下面的某一種形式，就從清單中取出，
並依原來的順序進入 `context`。不完全符合形式的項目仍然是一個文字的 `user_block`，和其他項目一樣。

比較時先去掉該項目文字結尾的空白，文字必須依形式所寫的那樣開頭與結尾：

| `kind` | 文字的形式 | `subject` | `content` |
|---|---|---|---|
| `terminal` | `<terminal name="NAME">OUTPUT</terminal>` | `NAME` | `OUTPUT`，去掉開頭的一個換行與結尾的一個換行 |
| `browser-tab` | `<browser tabGroupId="GROUP" tabId="N">ADDRESS</browser>` | `ADDRESS` 的主機與路徑 | `ADDRESS` |
| `browser-instructions` | `<browser_instruction>TEXT</browser_instruction>` | 空 | `TEXT` |
| `selection` | `<ide_selection>The user selected the lines A to B from PATH:`、一個換行、`EXCERPT` 與 `</ide_selection>` | 檔案名稱加 `#A-B` | `EXCERPT` |

- **`terminal`：** `NAME` 到第一個引號為止，引號後面必須緊接 `>`。
- **`browser-tab`：** `GROUP` 有 1 到 256 個字元，不含 `:` 與空白；`N` 有 1 到 16 位數字；`ADDRESS` 可以為空，
  不含空白，最多 2048 個字元。`http` 或 `https` 位址的 `subject` 是主機，路徑不只是 `/` 時再加上路徑。其他
  協定（`file:`、`data:`、`javascript:`）與空位址的 `subject` 為空。不是絕對位址的文字則原樣作為 `subject`。
- **`selection`：** 第一行也可以是 `The user selected from PATH:`，不帶行號，這時 `subject` 只是檔案名稱。`A`
  與 `B` 有 1 到 10 位數字。第一行以 `:` 結尾（其後的 `\r` 會被忽略）；沒有換行時，`content` 為空。檔案名稱是
  `PATH` 中最後一個 `/` 之後的部分；當它以磁碟機代號開頭（`C:\`）時，是最後一個 `\` 之後的部分。以兩個斜線開頭
  的路徑原樣保留。
- **`NAME`、`GROUP`、`ADDRESS` 與 `PATH` 會進入標籤**，所以只有當它們各自不為空（`ADDRESS` 可以為空）、最多
  4096 個字元（`GROUP` 與 `ADDRESS` 的上限見上）、不含該區塊自己的結束標記，並且不含下列任何一種時，才會辨識為
  區塊：控制字元、U+2028、U+2029、文字方向控制字元（U+202A 到 U+202E 以及 U+2066 到 U+2069）、不成對的代理
  字元，或者英格蘭、蘇格蘭與威爾斯旗幟之外的不可見標籤字元（U+E0000 到 U+E007F）。
- **`content` 不經過過濾：** 它保持原樣，帶著其中的終端機控制碼與不可見字元。顯示文字的一方要先清理。

## 權限與控制

| 事件 | 來源 | 欄位 |
|---|---|---|
| `permission_requested` | stdout：`control_request` / `can_use_tool` | `request_id`, `tool_name`, `display_name`, `description`, `tool_use_id`, `input`, `suggestions`, `agent_id`, `default_to_no`, `suppress_always_allow_rule`, `decision_reason`, `decision_reason_type`, `decision_reason_code`, `mcp_server_source` |
| `permission_cancelled` | stdout：`control_cancel_request` | `request_id` |
| `control_acknowledged` | stdout：`control_response` | `request_id`, `is_error`, `response`, `error` |
| `commands_available` | stdout：帶有 `commands` 的 `control_response` 內容；`system/commands_changed` | `commands` |
| `models_available` | stdout：帶有 `models` 的 `control_response` 內容 | `models` |
| `auth_conflict_reported` | stdout：帶有 `commands`，且帶有 `models` 或 `account` 的 `control_response` 內容 | `conflict` |
| `settings_applied` | stdout：帶有 `applied` 的 `control_response` 內容 | `model`, `effort`, `has_effort`, `ultrathink_available` |
| `context_usage_reported` | stdout：帶有 `categories` 與 `totalTokens` 的 `control_response` 內容 | `usage` |

- 一個 `control_response` 先產生一個 `control_acknowledged`，接著依[控制](../controle/#如何讀取回覆內容)
  中表格的順序產生內容所含的事件。
- `commands[]`：`name`、`description`、`argument_hint`。
- `models[]`：`value`、`resolved_model`、`display_name`、`description`、`effort_levels`。
- `usage`：`total_tokens`、`max_tokens`、`percentage`（四捨五入的整數）、`categories[]`（`name`、`tokens`、
  `kind`）、`model`、`memory_files[]`（`path`、`tokens`）與 `agents[]`（`name`、`tokens`）。
- `conflict`：`token_source` 與 `api_key_source`；沒有衝突時為 `null`。
- `applied` 中沒有 `effort` 時，`settings_applied.has_effort` 為假。

### 一個問題（`AskUserQuestion`）

`AskUserQuestion` 是模型向使用者提問的工具。它像任何權限請求一樣抵達，即 `tool_name` 為 `AskUserQuestion` 的
`permission_requested`，`input` 中帶有這些問題。在 `question-answered` 情境中有兩個問題，請求在第 44 行：

<!-- fixture: question-answered.stream.ndjson:44 -->
```json
{"type": "control_request", "request_id": "77fde018-913a-467b-bbea-73675b40e7ab", "request": {"subtype": "can_use_tool", "tool_name": "AskUserQuestion", "input": {"questions": [{"question": "Which database should the demo use?", "header": "Database", "options": [{"label": "PostgreSQL", "description": "Relational, with JSON", "preview": "services:\n  db:\n    image: postgres"}, "…"], "multiSelect": false}, "…"]}, "tool_use_id": "toolu_01FYTwpQK2A1atwGWdmqvmEj"}}
```

程式庫讀取的 `input.questions[]` 的欄位（`ReadQuestions`）：

- `question`：問題的完整文字，同時也是它的回答的鍵。不能為空或只有空白，兩個問題的文字不能相同。
- `header`：簡短的標題。缺少或不是文字時為空。
- `multiSelect`：可以標記多個選項時為 `true`。其他任何值，或缺少，都視為假。
- `options[]`：選項，依順序排列。沒有 `options` 的問題得到空清單。每個選項有 `label`（必填：不能為空，也不能只有
  空白）、`description` 和 `preview`。不是文字的 `description` 或 `preview` 變為空值，只有空白的 `preview` 也是。

文字按 `claude` 送出的樣子原樣給出，不去掉空白。**讀取是嚴格的：** 只要有一項讀不出來（沒有 `questions` 或清單
為空、某一項不是物件、缺少 `question` 或某個 `label`，或它不是文字、為空、只有空白或含有沒有配對的 UTF-16 代理項，
兩個問題相同，或 `options` 不是清單），整個 `input` 就無法讀取。這樣就不會有人只回答一部分問題。

呼叫的結果會作為該工具的 `tool_result` 回到模型。結果讀取器（`ReadResult`，需要同一個請求的問題）依文字的開頭區分
五種情況：

| 結果 | 文字的開頭 | 程式庫讀取的內容 |
|---|---|---|
| 以選項回答 | `Your questions have been answered: ` | 各個回答 |
| 以文字回答 | `The user answered: ` | 各個回答 |
| 在訊息框中回答 | `The user responded: ` | 沒有回答：文字中沒有配對 |
| 未回答 | `The user did not answer the questions.`（去掉兩端空白後比較） | 空清單 |
| 其他 | 任何其他文字，或為空 | 什麼也不讀 |

前三種開頭按原樣比較，位於文字的最開頭。在 `question-answered` 情境中，結果是第一種情況：

<!-- fixture: question-answered.stream.ndjson:48 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "Your questions have been answered: \"Which database should the demo use?\"=\"PostgreSQL\", \"Which checks should run on each commit?\"=\"Lint, Unit tests\". You can now continue with these answers in mind.", "tool_use_id": "toolu_01FYTwpQK2A1atwGWdmqvmEj"}]}}
```

在 `question-typed` 中，回答是鍵入的文字，結果是第二種情況：

<!-- fixture: question-typed.stream.ndjson:24 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user answered: \"What should the release be called?\"=\"Call it Granite, after the rock.\". Read the answers carefully…", "tool_use_id": "toolu_01XUxUoVRypXTVqxXic3CZah"}]}}
```

沒有任何錄製包含第三種和第四種情況：它們的格式來自程式庫的程式碼和單元測試。

**`"問題"="回答"` 配對。** 開頭之後，文字列出各個回答，以 `, ` 分隔，每個回答寫成 `"` + 問題的完整文字 + `"="` +
回答 + `"`。程式庫透過標記 `"問題"="` 在文字中找到請求的每個問題，回答結束引號之後的內容（一則不帶引號的註記、結尾的句子）會被丟棄。
回答依問題的順序給出，文字回答了哪個問題就給出哪一個。如果文字無法解讀（某個標記出現兩次、第一個標記之前有文字、
沒有出現任何標記，或請求沒有問題），結果保持它的類型，但沒有回答。帶引號的問題，或含有 `", "` 的回答，只有在標記
不重複時才能解讀；無法解讀的內容會原樣顯示。

**結果的組成部分。** 使用者在回答旁邊寫的註記，在文字中位於回答的結束引號之後。如果註記裡有引號，單憑文字無法判斷回答
在哪裡結束：依標記讀取會把註記算進回答。`claude` 2.1.353 會隨結果一起送出文字的組成（2.1.337 不送出）。在
`question-noted` 情境中，第 36 行：

<!-- fixture: question-noted.stream.ndjson:36 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user answered: \"Which database should the demo use?\"=\"PostgreSQL\" notes: call it \"demo\" for now, \"Which checks should run on each commit?\"=\"Lint\".…", "tool_use_id": "toolu_01RP1LBtzAVvrH2Qgrirnq6Q"}]}, "tool_result_meta": [{"id": "toolu_01RP1LBtzAVvrH2Qgrirnq6Q", "parts": [{"kind": "wording", "length": 19}, {"kind": "wording", "length": 1}, {"kind": "question", "length": 35}, {"kind": "wording", "length": 3}, {"kind": "answer", "length": 10}, {"kind": "wording", "length": 1}, {"kind": "other", "length": 30}, "…"]}]}
```

`parts` 依順序涵蓋整段文字。`length` 以 UTF-16 單元計數，`kind` 說明這一段是什麼：`wording`（`claude` 自己的話）、
`question`、`answer`、`response`、`empty` 或 `other`（註記）。在工作階段檔案中，同樣的清單是該行的 `toolResultParts` 欄位；它沒有說明
屬於哪個結果，因此只在僅有一個 `tool_result` 的行中有效。只要有一個部分無法讀取（沒有 `kind`，或 `length` 不是大於等於零的
整數），整個清單就為空。

收到這些部分時，`ReadResult` 從中取出回答：每個 `question` 與下一個 `question` 之前的 `answer` 配對，其餘部分不計入。
只有當各個 `length` 的總和等於文字長度，而且每個 `question` 都是請求中的問題、只出現一次、有一個 `answer` 時，這些部分才有效。
無效或沒有收到時，依標記讀取。結果的類型一律由文字的開頭決定。

**每個問題的回答**是宿主在 `answers` 中送出的文字：單選時是選項的標籤；多選時是依標記順序用 `, ` 連接的標籤；鍵入的
文字原樣給出，不去掉空白，多選時放在標籤之後。只有空白的文字不算數。程式庫用 `SplitAnswer` 做反方向的拆分：給定問題和
回答，它傳回回答所包含的選項標籤（依順序，每個一次）和鍵入的文字（不是標籤的部分）。單選時，回答要麼是某個選項的
標籤，要麼是鍵入的文字。多選時，程式庫從左邊取出最長的標籤，它要麼是剩下的全部，要麼後面跟著 `, `；末尾剩下的就是鍵入的
文字。

**拒絕**這個問題是一個拒絕，附上訊息 `The user doesn't want to proceed with this tool use. The tool use was
rejected (eg. if it was a file edit, the new_string was NOT written to the file). STOP what you are doing and wait
for the user to tell you how to proceed.`，不帶 `interrupt`。`claude` 把它記錄為帶 `is_error: true` 和這段文字的
`tool_result`（`question-declined` 情境，第 25 行）。對 `ReadResult` 來說，這段文字是「其他」。

<!-- fixture: question-declined.stream.ndjson:25 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user doesn't want to proceed with this tool use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to the file). STOP what you are doing and wait for the user to tell you how to proceed.", "is_error": true, "tool_use_id": "toolu_01WrxtSMqW8K9W1bugXWG5Q6"}]}}
```

## 背景工作

| 事件 | 來源 | 欄位 |
|---|---|---|
| `agent_task_started` | stdout：`system/task_started` | `task_id`, `tool_use_id`, `description`, `agent_type`, `is_background`, `depth`, `task_type`, `prompt` |
| `agent_task_progress` | stdout：`system/task_progress` | `task_id`, `tool_use_id`, `activity`, `tokens`, `tool_uses`, `duration_ms` |
| `agent_task_updated` | stdout：`system/task_updated` | `task_id`, `status`, `is_backgrounded` |
| `agent_task_finished` | stdout：`system/task_notification`；對話記錄：`user` 行中的 `<task-notification>` 文字 | `task_id`, `tool_use_id`, `status`, `summary`, `tokens`, `tool_uses`, `duration_ms` |
| `background_tasks_changed` | stdout: `system/background_tasks_changed` | `tasks` |

- `task_type` 對子智慧體為 `local_agent`，對命令為 `local_bash`，對 workflow 為 `local_workflow`。
- `depth` 即 `spawn_depth`（行中未說明時為 1）。
- `tokens`、`tool_uses` 與 `duration_ms` 來自該行的 `usage`。
- `background_tasks_changed.tasks[]`：`task_id`、`task_type` 與 `description`。每一行都帶來完整的清單，
  並取代上一行的清單；空清單表示沒有工作在執行。沒有 `task_id` 的項目會被略過。
  如果一行有項目，卻沒有任何一個帶 `task_id`，就不產生事件，上一份清單繼續有效。對話記錄中從不出現這一行。

## 沒有任何錄製涵蓋的事件

這些事件來自 58 份錄製中都沒有的行。它們的結構以 .NET 程式庫的程式碼與單元測試為準，也就是這裡所寫的內容。
當某份錄製包含它們時，會以它核對本表。

| 事件 | 來源 | 欄位 |
|---|---|---|
| `hook_started` | stdout 與對話記錄：`system/hook_started` | `hook_id`, `hook_event` |
| `hook_finished` | stdout 與對話記錄：`system/hook_response` | `hook_id` |
| `command_lifecycle` | stdout：`command_lifecycle` | `command_uuid`, `state`, `ran_ahead` |
| `per_turn_effort_changed` | stdout：`system/per_turn_effort_changed` | 無 |
| `usage_limits_reported` | stdout：`rate_limit_event`；帶有 `rate_limits` 的 `control_response` 內容 | `limits` |
| `account_reported` | stdout：帶有 `account` 的 `control_response` 內容 | `account` |
| `remote_control_changed` | stdout 與對話記錄：`system/bridge_state`；帶有 `session_url` 的 `control_response` 內容 | `state`, `url`, `detail` |
| `model_refusal_fallback` | stdout：`system/model_refusal_fallback` | `original_model`, `fallback_model`, `category` |
| `peer_message_hold` | stdout：`system/peer_message_hold` | `state`, `from`, `message_uuid`, `from_name`, `cause`, `outcome` |

- `hook_started.hook_event` 是掛鉤所回應的事件：`SessionStart`、`Setup`、`PreToolUse`……
- `command_lifecycle.state` 為 `queued`、`started`、`completed`、`cancelled`、`discarded` 或 `refused`
  （見[命令](../comandos/#帶-uuid)）。
- `per_turn_effort_changed` 表示提示中的 `ultrathink` 一詞提高了這一輪的 effort。
- `limits`：`windows[]`（`name`、`utilization`、`resets_at`、`model`）與 `is_snapshot`。`rate_limit_event`
  只帶有變動的視窗，`utilization` 介於 0 到 1，`resetsAt` 為 Unix 秒；`get_usage` 的回覆是一份完整快照
  （`is_snapshot` 為真）。
- `account`：`auth_method`（`claudeai`、`api-key`、`bedrock`、`vertex`、`foundry`、`gateway` 或
  `third-party`）、`email`、`organization` 與 `plan`（方案名稱，例如 "Max"）。
- `model_refusal_fallback`：`claude` 的防護機制切換了模型，回覆來自 `fallback_model`。
- `peer_message_hold.state` 為 `held`、`released` 或 `dropped`：來自另一個工作階段、被 `claude` 暫扣等待
  使用者審閱的訊息。

## 工作階段的事件

| 事件 | 來源 | 欄位 |
|---|---|---|
| `control_replied` | `ClaudeSession`，而不是讀取器：對它送出的請求的回覆 | `command`, `reply` |

它以 `request_id` 把工作階段送出的請求（`command`）和回覆它的 `control_acknowledged`（`reply`）配成一對。
它不會出現在預期結果中，因為它不是來自某一行。

## 不產生事件的行

- `message_delta` 與 `message_stop` 的 `stream_event`；
- `system/model_refusal_no_fallback`；
- 任何不是 `can_use_tool` 的 `control_request`（傳輸層以錯誤回覆，見
  [控制](../controle/#無人處理的請求)）；
- 所有 `type` 或 `subtype` 未知的行。
