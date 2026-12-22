# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

## [0.4.0] - 2026-12-22

### Added
- **The parts of a tool result.** `ToolResultBlock.Parts` says what the text of the result is made of, as `ResultPart`s: a `Kind` (`question`, `answer`, `wording`, `other`…) and a `Length` in UTF-16 units. A newer claude sends them for some tools (seen in 2.1.353, not in 2.1.337), in `tool_result_meta` on stdout and in `toolResultParts` in the session file. The list is empty when they did not come, or when one of them cannot be read.
- **`AskUserQuestion.ReadResult(text, questions, parts)`,** which takes the answers from the parts. A note that a person wrote beside an answer, with quotes in it, ended up in the answer: the text alone does not say where the answer ends. When the parts do not fit the text or the questions, it reads the text alone, as before. The overload with two parameters stays and does not change.
- **One recorded scenario,** `question-noted`, recorded with Claude Code 2.1.353: 58 recordings in `fixtures/`, 29 scenarios. The recorder writes a note beside an answer (`"notas"`, next to `"responder"`) and has one new expectation, `pergunta_com_nota`.
- The specification describes the parts, in the five languages: where they come (page Protocol) and how the answers are read from them (page Events).

### Changed
- **The expected results have one more field:** `parts` in every `tool_result` block, empty in all the recordings but `question-noted`.
- The recorder drops the `system/ui_panes` line, which names the plugins of whoever recorded. The privacy tests look for it.

## [0.3.0] - 2026-12-05

### Added
- **The `AskUserQuestion` tool.** `AskUserQuestion.ReadQuestions` reads the questions out of the `input` of a permission request (`AskedQuestion` and `QuestionOption`). It is strict: when one item cannot be read, the whole input is unreadable (null), so that no host answers only part of the questions. `AskUserQuestion.ReadResult` reads the text of the claude's result into a `QuestionResult`, with one of five `QuestionOutcome`s and the answers when they can be deciphered. `SplitAnswer` takes an answer apart into its labels and its typed text (`AnswerParts`), and `JoinAnswer` puts it together. `ToolName`, `DeclineMessage`, `AnswerSeparator` and `MaxAnswersLength` are public.
- **`AnswerPermission.Answers`,** the answers to the questions of a request, as `QuestionAnswer`s. It is an `init` property, not a constructor parameter, so the three-parameter constructor stays and a host of the 0.2 compiles unchanged; `null` is the empty list. Only an `Allow` carries answers. `StdinWriter` writes them as an `answers` object after the `input` in `updatedInput`.
- **`PermissionLedger.TryTake(AnswerPermission, out PermissionRequested?)`,** which checks the answers before it takes the request out of the ledger. An answer that does not fit throws `ArgumentException` and the request stays pending. `StdinWriter`, `ProcessTransport` and `ClaudeSession` use the same check. It refuses an answer with a decision other than `Allow`, for a tool other than `AskUserQuestion`, to a question the request did not ask, twice to the same question, empty or of only blank space, or with a UTF-16 surrogate with no partner; an `input` with no readable questions or that already has `answers`; and answers that together have more than 32,768 characters.
- **Three recorded scenarios,** `question-answered`, `question-typed` and `question-declined`, recorded with Claude Code 2.1.337: 56 recordings in `fixtures/`, 28 scenarios. The recorder answers a question with an object (`{"responder": {"<question>": "<answer>"}}`) and has three new expectations, `pergunta_respondida:rotulos`, `pergunta_respondida:livre` and `pergunta_recusada`.
- **The specification says how a question is asked and answered,** in the five languages: the answer to a question and the rule that checks it (page Control), the fields of the questions and the texts of the result (page Events). The three recordings are kept in `site/spec-fixtures/` for the examples.

### Fixed
- The `image` scenario asks the model to open the file with `Read`, and the recorder refuses a recording with no image in a tool result (`resultado_imagem:Read`). The weekly re-recording lost it without a word: a newer model answers from the attached image alone, and this is the only recording with such a result.

## [0.2.1] - 2026-12-03

### Changed
- **A `background_tasks_changed` line with no entry that can be read gives no event.** A line that has entries and none with a `task_id` gave an empty list, which means that nothing runs; the line does not say that. The list before it now stays in force. An empty list comes only from a line whose list is empty.
- The specification says three things it left out, in the five languages: how a context block of the IDE is recognized, what the advisor's call gives while it arrives, and that the deltas of a block the reader does not read still come.

### Fixed
- **A `netstandard2.0` library that awaits or disposes a session now loads under .NET 6 or later.** It ended in a `FileNotFoundException` for `Microsoft.Bcl.AsyncInterfaces`: such a library names that assembly for `IAsyncEnumerable` and `IAsyncDisposable`, and only the `netstandard2.0` build of the package depended on it. The `net6.0` build depends on it too now. An app that targets .NET 6 or later directly, or the .NET Framework, was not affected.
- The recorder and the privacy test find the project folder Claude Code names with a hash under any temporary folder, not only under one named `Temp`.
- **The weekly re-recording no longer breaks the examples of the specification.** They were lines of the recordings in `fixtures/`, named by line number, and a new recording changes ids, counts and positions. The twelve recordings the pages quote are kept in `site/spec-fixtures/`, as they were at version 0.2.0. `tools/test_site_spec.py` checks each example against that copy, and checks that the recording of today still has a line with the shape of each example: the same keys and the same `type`, `subtype` or `event`.

## [0.2.0] - 2026-11-29

### Added
- **The advisor's blocks.** `AdvisorUseBlock` (a `server_tool_use` named `advisor`) and `AdvisorResultBlock` (an `advisor_tool_result`), with the `AdvisorOutcome` of the verdict: reviewed, declined or unavailable. Another server tool, or a verdict of a kind not known, gives no block.
- **`BackgroundTasksChanged`,** the whole list of the tasks running in the background (`system/background_tasks_changed`), each a `BackgroundTaskEntry`. The line gave no event before.
- **`StopTask`,** the control request that stops a background task (`stop_task`).
- **The IDE context of a message is public:** `IdeContextBlock` and `UserBlock.Context`. The parser takes these blocks out of the text, so a user of the events had nowhere else to read them.
- **A session tells the request id of a control command:** `ClaudeSession.SendAsync(command, out var requestId)`. The id is there when the call returns, before the command reaches the transport, so an event handler that cannot wait for the send can follow the reply by it. It is null when nothing is sent, because the transport has closed. The session still makes the id.
- **Four recorded scenarios,** `advisor`, `bash-ansi`, `stop-task` and `workflow`, from Claude Visual Chat: 50 recordings in `fixtures/`, each with its expected result. The recorder takes a scenario's model and extra arguments, stops a background task as a step, cuts every `encrypted_content` and replaces the project folder Claude Code 2.1.330 names with a hash.
- **The specification on the site**, in the five languages: six pages under `spec/`, for the protocol, the commands, the control requests, the transport, the events and the fixtures. Every example line is a line of a recording or of the stdin writer.
- `tools/test_site_spec.py`, which checks each example against the recording it names and the table of events against the expected results, in every language; CI runs it. `check-dist.mjs` also checks that each link between the pages of the specification leads to a heading that exists.

### Changed
- **The expected results have one more field:** `context` in every `user_block`, empty in all the recordings. A block of the advisor has the kind `advisor_use` or `advisor_result`.
- The recording `subagent` was sanitized again: it held a project folder named with a hash of the recorder's folder. The privacy tests now look for one.

### Fixed
- **A `netstandard2.0` library that uses this package now runs under .NET 6 or later.** It could not set an init-only property of a command or of an event, nor copy one with `with`: the call ended in a `MissingMethodException`, because the two builds of the package sign those setters with different marker types. The `net6.0` build now forwards the marker of the `netstandard2.0` build to the runtime's. An app that targets .NET 6 or later directly, or the .NET Framework, was not affected.

## [0.1.0] - 2026-11-24

The first release.

### Added
- Repository skeleton: documentation in five languages, CI, the site and an empty .NET solution for both targets.
- **The .NET library, `ClaudeCliProtocol`,** for `netstandard2.0` and `net6.0`, with no UI dependency. The events, the content blocks, `StreamJsonParser` and `TranscriptParser` come from Claude Visual Chat 0.10.0, where they lived inside the Avalonia control.
- **Commands as data.** `ClaudeCommand` and its records say what to send to the claude; `StdinWriter` writes the line. The answer to a permission request has no field for the tool's input: it comes from the request the claude sent.
- **`PermissionLedger`,** the permission requests that wait for an answer. Each one is handed out once, so a second answer to the same request finds nothing.
- **`IClaudeTransport` and `ReplayTransport`.** A transport carries lines one way and commands the other; `ReplayTransport` plays a recording.
- **`ClaudeSession`,** which reads a transport into typed events and keeps the state the lines tell: busy, pending permission requests, session id, confirmed mode and model. A read that throws leaves the session closed and idle; a command sent after the transport closed is not sent and answers false; an exception thrown by a `StateChanged` subscriber is dropped.
- **The 42 recordings of `fixtures/`** (21 scenarios) and the expected result of each one, in a neutral JSON format that a library in any language can produce.
- **`ProcessTransport`,** which starts `claude -p` on this machine and talks to it. The command line is a fixed list plus a few checked values (`ClaudeArguments`); the stderr is read and dropped; `ExitCode` tells how the claude ended; disposing ends its process tree (on .NET 6 or later, and on Windows). It answers a permission request from the request it read itself, once. A running claude holds no thread of the thread pool: the two reads have threads of their own. A start that fails, or a dispose during the start, leaves no process behind and a closed transport; a `StateChanged` subscriber that throws is dropped; a permission mode asked for at run time goes through the same list as the one of the start; the path of the claude, when given, must be absolute.
- **`ClaudeLocator`,** which finds `claude` on the PATH and never looks in the current folder.
- **A console example** in `examples/dotnet-console`, and an opt-in test against the real claude (`CCP_LIVE_CLAUDE=1`).
- **The fixture recorder** (`tools/gravar.py`), from Claude Visual Chat. The weekly workflow records the scenarios that have a recording, writes the expected results again and runs the privacy tests, in a job with no write access to the repository; a second job opens the pull request. The privacy tests also look for a credential and an e-mail address.
