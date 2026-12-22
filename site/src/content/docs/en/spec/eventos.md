---
title: Events
description: The table of the events the readers produce — which line each one comes from, the fields, and which ones no recording exercises.
---

A reader turns each line into none, one or more typed events. This page is their reference: the
name, the line it comes from and the fields. **The names are those of the expected result format**
(see [Fixtures](../fixtures/#the-expected-result)), in `snake_case`, and not those of the stream:
the `cwd` of the `system/init` line is the `working_directory` of `session_started`. A library in
another language may give its types other names, but the expected result it produces uses these.

Rules that hold for all of them:

- **The set of fields is fixed.** A field with no value is `null`; it does not disappear.
- **The values passed through** (the `input` of a `tool_use` and of a `permission_requested`, the
  `suggestions`, the `tool_use_result` and the `response` of a `control_acknowledged`) go as
  `claude` sent them, with its key names.
- **Live reader and file reader.** "stdout" means the reader of the lines of `claude -p`; "file"
  means the reader of the session file (`.jsonl`). Some events come from both. The "Comes from"
  column says where the line actually shows up: the `system` lines of tasks, hooks, `api_retry`,
  `thinking_tokens`, `commands_changed`, `bridge_state` and `local_command` are read by the same
  code in both readers, and yield an event from the file too when the file has them. Those of
  `init`, `status`, `per_turn_effort_changed`, `model_refusal_fallback` and `peer_message_hold` are
  stdout only.

## The session and the turn

| Event | Comes from | Fields |
|---|---|---|
| `session_started` | stdout: `system/init` | `session_id`, `model`, `working_directory`, `permission_mode`, `claude_version`, `terminal_commands`, `fast_mode_state`, `ultrathink_available` |
| `status_changed` | stdout: `system/status` | `status`, `permission_mode` |
| `turn_completed` | stdout: `result` | `subtype`, `is_error`, `duration_ms`, `cost_usd`, `input_tokens`, `output_tokens`, `api_duration_ms`, `error_message`, `fast_mode_state` |
| `system_notice` | stdout and file: `system/compact_boundary`, `system/api_retry` | `subtype`, `trigger`, `pre_tokens`, `post_tokens`, `error_message` |
| `informational` | stdout: `system/informational` | `level`, `text` |
| `thinking_tokens` | stdout: `system/thinking_tokens` | `estimated_tokens` |
| `prompt_cache_used` | stdout and file: the `usage` of an `assistant` line of the main conversation | `ttl`, `at` |

- `turn_completed.input_tokens` adds `input_tokens`, `cache_creation_input_tokens` and
  `cache_read_input_tokens`. `cost_usd` is `total_cost_usd`.
- `prompt_cache_used.ttl` is 1 h or 5 min, from `cache_creation` (`ephemeral_1h_input_tokens` or
  `ephemeral_5m_input_tokens`); `null` when the reply only read the cache.
- `informational.level` is `info`, `warning` or `error` (`info` when the line does not say). A hook
  that blocked the prompt sends a `warning` (`hook-blocked` scenario).

## The reply as it arrives

| Event | Comes from | Fields |
|---|---|---|
| `message_started` | stdout: `stream_event` / `message_start` | `message_id`, `parent_tool_use_id` |
| `block_started` | stdout: `stream_event` / `content_block_start` | `message_id`, `index`, `parent_tool_use_id`, `block` |
| `block_delta` | stdout: `stream_event` / `content_block_delta` | `message_id`, `index`, `parent_tool_use_id`, `kind`, `text`, `estimated_tokens` |
| `block_stopped` | stdout: `stream_event` / `content_block_stop` | `message_id`, `index`, `parent_tool_use_id` |

- The `message_id` of the last three is that of the last `message_start` of the same
  `parent_tool_use_id`; empty if there was none.
- `block_delta.kind` is `text`, `thinking` or `input_json`.
- The `block` of a `block_started` of `tool_use` has an empty `input` (`{}`).
- A block the reader does not read gives no `block_started`: that is the case of a
  `server_tool_use` other than the advisor (a web search, for example). The `block_delta` and the
  `block_stopped` of the same `index` come all the same, so a consumer ignores those of an `index`
  it did not see start.
- The advisor's call has no arguments: after the `block_started` of the `advisor_use` comes a
  `block_delta` of `kind` `input_json` with an empty `text`. The verdict comes whole in the
  `block_started` of the `advisor_result`, with no deltas.

## The messages

| Event | Comes from | Fields |
|---|---|---|
| `assistant_block` | stdout and file: `assistant`, one per block | `message_id`, `parent_tool_use_id`, `block`, `timestamp`, `thinking_duration_ms`, `uuid`, `supersedes`, `is_synthetic` |
| `user_block` | stdout and file: `user` (and `attachment` of `queued_command`, in the file) | `parent_tool_use_id`, `block`, `tool_use_result`, `is_meta`, `is_compact_summary`, `timestamp`, `images`, `is_synthetic`, `origin`, `uuid`, `is_queued_command`, `context` |
| `command_echo` | file: the `<command-name>` text of a `user` line | `name`, `arguments` |
| `command_output` | stdout and file: the `<local-command-stdout>` text; `system/local_command` | `text` |

- `assistant_block.is_synthetic` is true when `message.model` is `<synthetic>`.
- `assistant_block.supersedes` are the `uuid`s of the lines this one replaces (a reply `claude`
  discarded and wrote again).
- `user_block.origin` says where the message came from: `kind` (`human`, `peer`, `channel`,
  `task-notification`, `coordinator`, `plugin`…), `name`, `sender_task_id` and `subkind`.
- `user_block.context` holds the context blocks the IDE sends before the text: the output of a
  terminal, a browser tab, the browser instructions or an editor selection. Each one has `kind`
  (`terminal`, `browser-tab`, `browser-instructions` or `selection`), `subject` and `content`. The
  reader takes these blocks out of the text, so this is the only place they appear. No recording
  has one: the list is empty in all of them. The rule is in
  [The IDE's context blocks](#the-ides-context-blocks).
- `command_echo.name` comes without the slash.

### The blocks

The `block` field is an object with `kind` and the fields of the block:

| `kind` | Fields |
|---|---|
| `text` | `text` |
| `thinking` | `text` |
| `tool_use` | `id`, `name`, `input` |
| `tool_result` | `tool_use_id`, `text`, `is_error`, `non_execution_kind`, `images`, `parts` |
| `image` | `media_type`, `data` |
| `advisor_use` | `id` |
| `advisor_result` | `tool_use_id`, `outcome`, `text`, `error_code` |

The `text` of a `tool_result` joins the text blocks of the `content` with `\n`. The `data` of an
image goes as `{"length": …, "sha256": …}` in the expected result, not whole.

The last two belong to the advisor, a server tool (scenario `advisor`). `advisor_use` is the call:
a `server_tool_use` block named `advisor`. `advisor_result` is the verdict, an
`advisor_tool_result` block that comes in the assistant's message, not in a `user` line. `outcome`
is `reviewed`, `declined` (the verdict's `stop_reason` is `refusal`) or `unavailable` (with the
`error_code`). `text` is `null` when the verdict comes encrypted or does not come.

### The IDE's context blocks

The reader looks for these blocks in a message the person wrote: a `user` line with no `origin`, or
with `origin.kind` equal to `human`, whose `content` has two items or more and ends in a text item.
That last item is the message. If it is blank or is a command (`<command-name>`), nothing is taken
out. Otherwise, each text item before it that has one of the forms below leaves the list and goes
into `context`, in the order it came. An item that does not have the exact form stays a text
`user_block`, like any other.

The text of the item is compared without the white space at its end, and it has to start and end as
the form says:

| `kind` | Form of the text | `subject` | `content` |
|---|---|---|---|
| `terminal` | `<terminal name="NAME">OUTPUT</terminal>` | `NAME` | `OUTPUT`, without one line break at the start and one at the end |
| `browser-tab` | `<browser tabGroupId="GROUP" tabId="N">ADDRESS</browser>` | the host and the path of `ADDRESS` | `ADDRESS` |
| `browser-instructions` | `<browser_instruction>TEXT</browser_instruction>` | empty | `TEXT` |
| `selection` | `<ide_selection>The user selected the lines A to B from PATH:`, a line break, `EXCERPT` and `</ide_selection>` | the file name and `#A-B` | `EXCERPT` |

- **`terminal`:** `NAME` goes up to the first quote, which has to be followed by `>`.
- **`browser-tab`:** `GROUP` has 1 to 256 characters, with no `:` and no white space; `N` has 1 to
  16 digits; `ADDRESS` may be empty, has no white space and has up to 2048 characters. The `subject`
  of an `http` or `https` address is the host, plus the path when it is not just `/`. For another
  scheme (`file:`, `data:`, `javascript:`) and for an empty address, the `subject` is empty. A text
  that is not an absolute address goes whole.
- **`selection`:** the first line may also be `The user selected from PATH:`, without the lines, and
  then the `subject` is the file name alone. `A` and `B` have 1 to 10 digits. The first line ends in
  `:` (a `\r` after it is ignored); with no line break, the `content` is empty. The file name is
  what comes after the last `/` of `PATH`, or after the last `\` when it starts with a drive letter
  (`C:\`). A path that starts with two slashes goes whole.
- **`NAME`, `GROUP`, `ADDRESS` and `PATH` go into a label**, so the block is only recognized if each
  of them is not empty (`ADDRESS` may be), has up to 4096 characters (`GROUP` and `ADDRESS` have the
  limits above), does not have the closing tag of the block itself and has none of these: a control
  character, U+2028, U+2029, a control of the direction of the text (U+202A to U+202E and U+2066 to
  U+2069), a lone half of a surrogate pair, or an invisible tag character (U+E0000 to U+E007F)
  outside the flags of England, Scotland and Wales.
- **The `content` is not filtered:** it comes as it arrived, with whatever terminal codes and
  invisible characters it has. Whoever shows the text cleans it first.

## Permission and control

| Event | Comes from | Fields |
|---|---|---|
| `permission_requested` | stdout: `control_request` / `can_use_tool` | `request_id`, `tool_name`, `display_name`, `description`, `tool_use_id`, `input`, `suggestions`, `agent_id`, `default_to_no`, `suppress_always_allow_rule`, `decision_reason`, `decision_reason_type`, `decision_reason_code`, `mcp_server_source` |
| `permission_cancelled` | stdout: `control_cancel_request` | `request_id` |
| `control_acknowledged` | stdout: `control_response` | `request_id`, `is_error`, `response`, `error` |
| `commands_available` | stdout: the body of a `control_response` with `commands`; `system/commands_changed` | `commands` |
| `models_available` | stdout: the body of a `control_response` with `models` | `models` |
| `auth_conflict_reported` | stdout: the body of a `control_response` with `commands` and `models` or `account` | `conflict` |
| `settings_applied` | stdout: the body of a `control_response` with `applied` | `model`, `effort`, `has_effort`, `ultrathink_available` |
| `context_usage_reported` | stdout: the body of a `control_response` with `categories` and `totalTokens` | `usage` |

- A `control_response` gives a `control_acknowledged` and, after it, the events its body has, in
  the order of the table in [Control](../controle/#how-the-body-is-read).
- `commands[]`: `name`, `description`, `argument_hint`.
- `models[]`: `value`, `resolved_model`, `display_name`, `description`, `effort_levels`.
- `usage`: `total_tokens`, `max_tokens`, `percentage` (an integer, rounded), `categories[]`
  (`name`, `tokens`, `kind`), `model`, `memory_files[]` (`path`, `tokens`) and `agents[]` (`name`,
  `tokens`).
- `conflict`: `token_source` and `api_key_source`, or `null` when there is no conflict.
- `settings_applied.has_effort` is false when `applied` has no `effort`.

### A question (`AskUserQuestion`)

`AskUserQuestion` is the tool the model uses to ask the person questions. It arrives like any
permission request, a `permission_requested` with `tool_name` `AskUserQuestion`, and the `input`
carries the questions. In the `question-answered` scenario there are two, and the request is on
line 44:

<!-- fixture: question-answered.stream.ndjson:44 -->
```json
{"type": "control_request", "request_id": "77fde018-913a-467b-bbea-73675b40e7ab", "request": {"subtype": "can_use_tool", "tool_name": "AskUserQuestion", "input": {"questions": [{"question": "Which database should the demo use?", "header": "Database", "options": [{"label": "PostgreSQL", "description": "Relational, with JSON", "preview": "services:\n  db:\n    image: postgres"}, "…"], "multiSelect": false}, "…"]}, "tool_use_id": "toolu_01FYTwpQK2A1atwGWdmqvmEj"}}
```

The fields of `input.questions[]` that the library reads (`ReadQuestions`):

- `question`: the whole text of the question, which is also the key of its answer. It cannot be
  empty or only blank space, and two questions cannot have the same text.
- `header`: a short title. Empty when it is missing or is not text.
- `multiSelect`: `true` when more than one option can be marked. Any other value, or none, is false.
- `options[]`: the options, in order. A question with no `options` has an empty list. Each option has
  `label` (required: text that is not empty or only blank space), `description` and `preview`. A
  `description` or `preview` that is not text becomes null, and so does a `preview` of only blank
  space.

The texts come as `claude` sent them, not trimmed. **The reading is strict:** if one item cannot be
read (there is no `questions` or the list is empty, an item is not an object, a `question` or a
`label` is missing, is not text, is empty, is only blank space or has a UTF-16 surrogate with no
partner, two questions are the same, or `options` is not a list), the whole `input` is unreadable.
That way nobody answers only part of the questions.

The result of the call goes back to the model as the `tool_result` of the tool. The reader of
results (`ReadResult`, given the questions of the same request) tells five cases apart, by the start
of the text:

| Result | The text starts with | What the library reads |
|---|---|---|
| Answered with options | `Your questions have been answered: ` | the answers |
| Answered in words | `The user answered: ` | the answers |
| Answered in the message box | `The user responded: ` | no answers: the text has no pairs |
| Not answered | `The user did not answer the questions.` (compared without the blank space at the ends) | the empty list |
| Other | any other text, or empty | nothing |

The first three starts are compared as they come, at the start of the text. In the
`question-answered` scenario, the result is the first case:

<!-- fixture: question-answered.stream.ndjson:48 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "Your questions have been answered: \"Which database should the demo use?\"=\"PostgreSQL\", \"Which checks should run on each commit?\"=\"Lint, Unit tests\". You can now continue with these answers in mind.", "tool_use_id": "toolu_01FYTwpQK2A1atwGWdmqvmEj"}]}}
```

In `question-typed`, where the answer was typed text, the result is the second case:

<!-- fixture: question-typed.stream.ndjson:24 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user answered: \"What should the release be called?\"=\"Call it Granite, after the rock.\". Read the answers carefully…", "tool_use_id": "toolu_01XUxUoVRypXTVqxXic3CZah"}]}}
```

No recording has the third or the fourth case: their format comes from the code of the library and
from the unit tests.

**The `"question"="answer"` pairs.** After the start, the text lists the answers separated by `, `,
each as `"` + the whole text of the question + `"="` + the answer + `"`. The library finds each
question of the request by the mark `"question"="`, and what comes after the quote that closes the
answer (a note with no quotes, the closing sentence) is dropped. The answers come out in the order of the
questions, one for each question the text answers. If the text cannot be deciphered (a mark appears
twice, there is text before the first mark, no mark appears, or the request has no questions), the
result keeps its kind and has no answers. A question with quotes, or an answer with `", "`, is
deciphered only while the marks do not repeat; what cannot be deciphered shows up raw.

**The parts of the result.** A note the person writes beside an answer goes in the text after the
quote that closes the answer. If the note has quotes, the text alone does not say where the answer
ends: reading by the marks puts the note inside the answer. `claude` 2.1.353 sends, with the result,
what the text is made of (2.1.337 did not). In the `question-noted` scenario, line 36:

<!-- fixture: question-noted.stream.ndjson:36 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user answered: \"Which database should the demo use?\"=\"PostgreSQL\" notes: call it \"demo\" for now, \"Which checks should run on each commit?\"=\"Lint\".…", "tool_use_id": "toolu_01RP1LBtzAVvrH2Qgrirnq6Q"}]}, "tool_result_meta": [{"id": "toolu_01RP1LBtzAVvrH2Qgrirnq6Q", "parts": [{"kind": "wording", "length": 19}, {"kind": "wording", "length": 1}, {"kind": "question", "length": 35}, {"kind": "wording", "length": 3}, {"kind": "answer", "length": 10}, {"kind": "wording", "length": 1}, {"kind": "other", "length": 30}, "…"]}]}
```

`parts` covers the whole text, in order. `length` counts UTF-16 units, and `kind` says what the piece
is: `wording` (the words of `claude`), `question`, `answer`, `response`, `empty` or `other` (the
note). In the session file, the same list is the `toolResultParts` field of the line, and it counts
only on a line with a single `tool_result`, because it does not say which one it belongs to. If one of
the parts cannot be read (no `kind`, or a `length` that is not a whole number from zero up), the whole
list is empty.

When it gets the parts, `ReadResult` takes the answers from them: each `question` is paired with the
`answer` that comes before the next `question`, and the rest is left out. They count only if the
lengths add up to the length of the text and if each `question` is one of the request, appears once
and has one `answer`. When they do not count, or did not come, the reading is the one by the marks.
The kind of the result always comes from the start of the text.

**The answer to each question** is the text the host sent in `answers`: for a single choice, the
label of the option; for a multiple choice, the labels joined by `, ` in the order they were marked;
typed text goes as it is, not trimmed, and in a multiple choice it comes after the labels. A text of
only blank space does not count. The library goes the other way with `SplitAnswer`: given the
question and the answer, it gives back the labels of the options the answer holds, in order and once
each, and the typed text (what is not a label). For a single choice, the answer is the label of an
option or it is typed text. For a multiple choice, the library takes from the left the longest label
that is the whole rest or is followed by `, `; what is left at the end is the typed text.

**Declining** the question is a Deny with the message `The user doesn't want to proceed with this
tool use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to
the file). STOP what you are doing and wait for the user to tell you how to proceed.`, without
`interrupt`. `claude` records it as a `tool_result` with `is_error: true` and that text
(`question-declined` scenario, line 25). For `ReadResult`, that text is "Other".

<!-- fixture: question-declined.stream.ndjson:25 -->
```json
{"type": "user", "message": {"role": "user", "content": [{"type": "tool_result", "content": "The user doesn't want to proceed with this tool use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to the file). STOP what you are doing and wait for the user to tell you how to proceed.", "is_error": true, "tool_use_id": "toolu_01WrxtSMqW8K9W1bugXWG5Q6"}]}}
```

## Background tasks

| Event | Comes from | Fields |
|---|---|---|
| `agent_task_started` | stdout: `system/task_started` | `task_id`, `tool_use_id`, `description`, `agent_type`, `is_background`, `depth`, `task_type`, `prompt` |
| `agent_task_progress` | stdout: `system/task_progress` | `task_id`, `tool_use_id`, `activity`, `tokens`, `tool_uses`, `duration_ms` |
| `agent_task_updated` | stdout: `system/task_updated` | `task_id`, `status`, `is_backgrounded` |
| `agent_task_finished` | stdout: `system/task_notification`; file: the `<task-notification>` text of a `user` line | `task_id`, `tool_use_id`, `status`, `summary`, `tokens`, `tool_uses`, `duration_ms` |
| `background_tasks_changed` | stdout: `system/background_tasks_changed` | `tasks` |

- `task_type` is `local_agent` for a sub-agent, `local_bash` for a command and `local_workflow`
  for a workflow.
- `depth` is the `spawn_depth` (1 when the line does not say).
- `tokens`, `tool_uses` and `duration_ms` come from the `usage` of the line.
- `background_tasks_changed.tasks[]`: `task_id`, `task_type` and `description`. Each line brings
  the whole list and replaces the one before; an empty list means nothing runs. An entry without a
  `task_id` is skipped. A line that has entries and none with a `task_id` gives no event, and the
  list before it stays in force. The session file never has this line.

## The ones no recording exercises

These events come from lines the 58 recordings do not have. Their shape is in the code of the .NET
library and in the unit tests, and it is what is here. When a recording brings them, this table is
checked against it.

| Event | Comes from | Fields |
|---|---|---|
| `hook_started` | stdout and file: `system/hook_started` | `hook_id`, `hook_event` |
| `hook_finished` | stdout and file: `system/hook_response` | `hook_id` |
| `command_lifecycle` | stdout: `command_lifecycle` | `command_uuid`, `state`, `ran_ahead` |
| `per_turn_effort_changed` | stdout: `system/per_turn_effort_changed` | none |
| `usage_limits_reported` | stdout: `rate_limit_event`; the body of a `control_response` with `rate_limits` | `limits` |
| `account_reported` | stdout: the body of a `control_response` with `account` | `account` |
| `remote_control_changed` | stdout and file: `system/bridge_state`; the body of a `control_response` with `session_url` | `state`, `url`, `detail` |
| `model_refusal_fallback` | stdout: `system/model_refusal_fallback` | `original_model`, `fallback_model`, `category` |
| `peer_message_hold` | stdout: `system/peer_message_hold` | `state`, `from`, `message_uuid`, `from_name`, `cause`, `outcome` |

- `hook_started.hook_event` is the event the hook serves: `SessionStart`, `Setup`, `PreToolUse`…
- `command_lifecycle.state` is `queued`, `started`, `completed`, `cancelled`, `discarded` or
  `refused` (see [Commands](../comandos/#with-uuid)).
- `per_turn_effort_changed` says that the word `ultrathink` in a prompt raised the effort of the
  turn.
- `limits`: `windows[]` (`name`, `utilization`, `resets_at`, `model`) and `is_snapshot`. A
  `rate_limit_event` carries only the windows that changed, with `utilization` from 0 to 1 and
  `resetsAt` in Unix seconds; the answer to a `get_usage` is a whole snapshot (`is_snapshot` true).
- `account`: `auth_method` (`claudeai`, `api-key`, `bedrock`, `vertex`, `foundry`, `gateway` or
  `third-party`), `email`, `organization` and `plan` (the name of the plan, such as "Max").
- `model_refusal_fallback`: `claude`'s safeguards switched the model, and the reply comes from
  `fallback_model`.
- `peer_message_hold.state` is `held`, `released` or `dropped`: a message from another session that
  `claude` held back for the user to review.

## The session's event

| Event | Comes from | Fields |
|---|---|---|
| `control_replied` | `ClaudeSession`, not a reader: the answer to a request it sent | `command`, `reply` |

It joins the request the session sent (`command`) to the `control_acknowledged` that answered it
(`reply`), by the `request_id`. It does not show up in the expected result, because it does not come
from a line.

## Lines that yield no event

- `stream_event` of `message_delta` and of `message_stop`;
- `system/model_refusal_no_fallback`;
- any `control_request` that is not `can_use_tool` (the transport answers with an error, see
  [Control](../controle/#the-request-nobody-serves));
- every line of unknown `type` or `subtype`.
