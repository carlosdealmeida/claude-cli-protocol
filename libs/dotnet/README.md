# ClaudeCliProtocol

The stream-json protocol of `claude -p` ([Claude Code](https://github.com/anthropics/claude-code))
for .NET: typed events, commands, a session and swappable transports. No UI and no UI dependency.

> Community project, not affiliated with or endorsed by Anthropic.

## Status

**Version 0.4.0 is the fifth release.** The library reads and writes the protocol, starts the
`claude -p` of the machine (`ProcessTransport`) and passes the 58 recordings of the repository, on
both targets. The transport is tested against a make-believe `claude`; against a real one (2.1.331,
on Windows) it has run once, with one short message, in a test that runs only when asked. Follow the
[roadmap](https://github.com/carlosdealmeida/claude-cli-protocol/blob/master/README.en.md#roadmap).

## What is in it

- **Events:** `StreamJsonParser` turns the lines `claude -p --output-format stream-json` writes
  into `ClaudeEvent`s; `TranscriptParser` does the same for a session file (`.jsonl`). Neither
  throws: a line they do not understand gives no event.
- **Commands:** `ClaudeCommand` and its records (`SendUserMessage`, `AnswerPermission`,
  `SetPermissionMode`, `SetModel`, `Interrupt`…) are plain data. `StdinWriter` turns one into the
  JSON line for the stdin of `claude`.
- **Transport:** `IClaudeTransport` carries lines one way and commands the other.
  `ProcessTransport` starts the `claude` of this machine, with a checked command line, and ends its
  process tree when disposed (on .NET 6 or later, and on Windows; a .NET Standard 2.0 consumer on
  another system ends only the claude itself). `ReplayTransport` plays a recording.
- **Session:** `ClaudeSession` reads a transport into events and keeps the state the lines tell:
  busy, pending permission requests, session id, confirmed mode and model. It makes the request id
  of each control command and hands the reply back with the command (`ControlReplied`);
  `SendAsync(command, out var requestId)` also tells the id, at once, for a caller that follows the
  reply by it.

Came from [Claude Visual Chat](https://github.com/carlosdealmeida/claude-visual-chat) 0.10.0, whose
`Protocol/` folder this library now holds on its own.

## Use

Talk to the claude of this machine:

```csharp
using ClaudeCliProtocol;

var transport = new ProcessTransport(new ProcessTransportOptions(projectFolder));
await using var session = new ClaudeSession(transport);
transport.Start();

await session.SendAsync(new SendUserMessage("Change line 3 of notes.md."));
await foreach (var e in session.ReadEventsAsync())
{
    if (e is BlockDelta { Kind: DeltaKind.Text, ParentToolUseId: null } delta)
    {
        Console.Write(delta.Text); // the reply, piece by piece
    }
    else if (e is PermissionRequested request)
    {
        // the transport writes the answer with the input it read from the claude itself
        await session.SendAsync(new AnswerPermission(request.RequestId, PermissionDecision.Allow));
    }
    else if (e is TurnCompleted)
    {
        break;
    }
}
```

`ReadEventsAsync` is read once per session. The example leaves the loop at the end of the first
turn; an application keeps the same loop for the whole conversation and sends each new message
from it or from another thread.

`ProcessTransportOptions` takes the folder, the permission mode (`plan`, `default`, `acceptEdits`
or `auto`), a session to resume, the model, the effort and extra environment variables
(`CLAUDE_CONFIG_DIR` selects the account). Every value that reaches the command line is checked
before anything starts, and a permission mode asked for later goes through the same list. The
path of the claude, when given, must be absolute. The claude's stderr is read and dropped; `ExitCode` tells how it ended.
There is a complete console chat in
[examples/dotnet-console](https://github.com/carlosdealmeida/claude-cli-protocol/tree/master/examples/dotnet-console).

Read a line the claude wrote:

```csharp
using ClaudeCliProtocol;

var parser = new StreamJsonParser(); // one per conversation: it keeps state between lines
foreach (var e in parser.Parse(line))
{
    if (e is SessionStarted started) Console.WriteLine("session " + started.SessionId);
}
```

Play a recording through a session:

```csharp
await using var session = new ClaudeSession(ReplayTransport.FromFile(path));
await foreach (var e in session.ReadEventsAsync())
{
    if (e is PermissionRequested request)
    {
        // the answer names the request and the decision; the tool's input is not the caller's to send
        await session.SendAsync(new AnswerPermission(request.RequestId, PermissionDecision.Allow));
    }
}
```

Write a line for the claude. This is for the code that owns the stdin of `claude`:

```csharp
var message = StdinWriter.Write(new SendUserMessage("hello"));

// the ledger saw the request when it was read from the claude's stdout; it hands each request out once,
// and it checks the answers of a question before it does
if (ledger.TryTake(answer, out var request))
{
    var line = StdinWriter.Write(answer, request!);
}
```

## A question

The claude asks questions with its `AskUserQuestion` tool, through a permission request.
`AskUserQuestion.ReadQuestions` reads them out of the request's input, and the answers go in
`AnswerPermission.Answers`: one `QuestionAnswer` per question, named by the question's whole text.
`AskUserQuestion.JoinAnswer` writes a multiple-choice answer (the labels joined by `, `, the typed
text last).

```csharp
using System.Linq;
using ClaudeCliProtocol;

await using var session = new ClaudeSession(ReplayTransport.FromFile(path));
await foreach (var e in session.ReadEventsAsync())
{
    if (e is PermissionRequested { ToolName: AskUserQuestion.ToolName } request
        && AskUserQuestion.ReadQuestions(request.Input) is { } questions)
    {
        // here, the first option of each question (two for a multiple choice); JoinAnswer also takes a typed text
        var answers = questions.Select(q => new QuestionAnswer(q.Question,
            AskUserQuestion.JoinAnswer(q.Options.Take(q.MultiSelect ? 2 : 1).Select(o => o.Label), typed: null)));
        await session.SendAsync(new AnswerPermission(request.RequestId, PermissionDecision.Allow) { Answers = answers.ToList() });
    }
}
```

`ReadQuestions` is `null` when any item cannot be read, so that no host answers only part of the
questions. Only an `Allow` carries answers; to decline, send a `Deny` with
`AskUserQuestion.DeclineMessage`. An answer that does not fit the request (a question it did not
ask, an answer twice, an empty one, more than `MaxAnswersLength` characters) throws an
`ArgumentException` and the request stays pending. `SplitAnswer` takes an answer apart again
into its labels and its typed text.

`AskUserQuestion.ReadResult` reads the text of the claude's result. Give it the parts of the result
too: a newer claude (seen in 2.1.353, not in 2.1.337) says which piece of the text is the answer and
which is a note the person wrote beside it. With no parts, or with parts that do not fit the text, it
reads the text alone, and a note that has quotes ends up in the answer.

```csharp
// block is the ToolResultBlock of the call, questions are the ones its request asked
var result = AskUserQuestion.ReadResult(block.Text, questions, block.Parts);
```

## The permission answer rule

The answer to a permission request always carries the tool's `input` and the
`permission_suggestions` the process side received from `claude` itself.

- **Who sends a command** chooses the request, the decision, the message and, for a question, the
  answers. `AnswerPermission` has no field for the input or for the suggestions, and
  `ClaudeSession.SendAsync` sends an answer only for a request that is pending, once. The answers
  of a question are checked against the questions of the request first, and an answer that does not
  fit throws an `ArgumentException` and leaves the request pending.
- **Who writes to the stdin of `claude`** builds the line. It keeps a `PermissionLedger` fed only
  with events it parsed itself from the claude's stdout, takes the request from it with `TryTake`
  (a second answer to the same request finds nothing; `TryTake(answer, out var request)` also
  checks the answers of a question before it hands the request out) and gives that request to
  `StdinWriter`.
- **`StdinWriter.Write(answer, request)` trusts the request it is given.** It is a building block
  for the side that owns the process. That side must never pass it a request, an input or
  suggestions that came with a command or from whoever sent it; the library cannot enforce that for
  a caller that does otherwise.

`ProcessTransport` is that side for a claude on this machine: it keeps a ledger of its own, fed by
the lines it reads from the claude's stdout, and writes each answer from the request that ledger
holds. An answer to a request that is not pending there writes nothing, and one whose answers
do not fit the request throws an `ArgumentException`.

## Targets and dependencies

- `netstandard2.0` and `net6.0`.
- `System.Text.Json` 8.0.5 and `Microsoft.Bcl.AsyncInterfaces` 8.0.0, on both. Nothing else. .NET 6
  has the async interfaces itself; the package comes along there so that a `netstandard2.0` library
  compiled against this one, which names that assembly, loads in an app on .NET 6 or later.

## Documentation

The repository has the documentation in five languages (Portuguese, English, Spanish, Simplified
and Traditional Chinese), the recordings the library is tested against, with the expected result
of each one, and the security policy:

<https://github.com/carlosdealmeida/claude-cli-protocol>

## License

[MIT](https://github.com/carlosdealmeida/claude-cli-protocol/blob/master/LICENSE)
