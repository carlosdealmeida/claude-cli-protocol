using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace ClaudeCliProtocol.Tests
{
    public class ClaudeSessionTests
    {
        private const string Init =
            "{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"s1\",\"model\":\"claude-opus-5-5\"," +
            "\"cwd\":\"C:\\\\demo\\\\app\",\"permissionMode\":\"default\",\"claude_code_version\":\"2.1.310\"}";

        private const string Result =
            "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":false,\"duration_ms\":10," +
            "\"usage\":{\"input_tokens\":1,\"output_tokens\":2}}";

        private static string CanUseTool(string requestId, string toolUseId) =>
            "{\"type\":\"control_request\",\"request_id\":\"" + requestId + "\",\"request\":{\"subtype\":\"can_use_tool\"," +
            "\"tool_name\":\"Write\",\"tool_use_id\":\"" + toolUseId + "\",\"input\":{\"file_path\":\"a.txt\"}," +
            "\"permission_suggestions\":[{\"type\":\"setMode\",\"mode\":\"acceptEdits\",\"destination\":\"session\"}]}}";

        private static string Success(string requestId, string body = "{}") =>
            "{\"type\":\"control_response\",\"response\":{\"subtype\":\"success\",\"request_id\":\"" + requestId +
            "\",\"response\":" + body + "}}";

        private static string Error(string requestId) =>
            "{\"type\":\"control_response\",\"response\":{\"subtype\":\"error\",\"request_id\":\"" + requestId +
            "\",\"error\":\"not now\"}}";

        private static async Task<List<ClaudeEvent>> Drain(ClaudeSession session)
        {
            var events = new List<ClaudeEvent>();
            await foreach (var e in session.ReadEventsAsync()) events.Add(e);
            return events;
        }

        private static string SentId(ScriptedTransport transport, int index = -1)
        {
            var command = index < 0 ? transport.Sent.Last() : transport.Sent[index];
            return ((ControlCommand)command).RequestId!;
        }

        // ---------------------------------------------------------------- state

        [Fact]
        public async Task The_init_line_gives_the_session_id_the_model_and_the_mode()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            Assert.Null(session.SessionId);
            Assert.Null(session.Model);
            Assert.Null(session.PermissionMode);
            transport.Enqueue(Init);
            transport.Enqueue("{\"type\":\"system\",\"subtype\":\"status\",\"status\":null,\"permissionMode\":\"plan\"}");
            transport.Close();

            var events = await Drain(session);

            Assert.IsType<SessionStarted>(events[0]);
            Assert.Equal("s1", session.SessionId);
            Assert.Equal("claude-opus-5-5", session.Model);
            Assert.Equal("plan", session.PermissionMode); // the status line came after the init
        }

        [Fact]
        public async Task A_message_makes_the_session_busy_until_its_result()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            Assert.False(session.IsBusy);

            Assert.True(await session.SendAsync(new SendUserMessage("hi")));

            Assert.True(session.IsBusy);
            Assert.Equal("hi", Assert.IsType<SendUserMessage>(Assert.Single(transport.Sent)).Text);
            transport.Enqueue(Init); // the init of our own turn opens no second one
            transport.Enqueue(Result);
            transport.Close();
            var busyAtEachEvent = new List<bool>();
            await foreach (var _ in session.ReadEventsAsync()) busyAtEachEvent.Add(session.IsBusy);

            Assert.Equal(new[] { true, false }, busyAtEachEvent);
        }

        [Fact]
        public async Task A_message_folded_into_the_running_turn_does_not_leave_the_session_busy()
        {
            // the "queued" recording: two messages were sent, the second while the first turn ran a command; the
            // claude took it into that same turn, so the stream has one init and one result
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new SendUserMessage("first"));
            await session.SendAsync(new SendUserMessage("second"));
            foreach (var line in FixtureFiles.StreamLines("queued")) transport.Enqueue(line);

            var busyAtTheLastLine = true;
            var results = 0;
            var reading = Task.Run(async () =>
            {
                await foreach (var e in session.ReadEventsAsync())
                {
                    busyAtTheLastLine = session.IsBusy;
                    if (e is TurnCompleted) results++;
                }
            });
            transport.WaitForReader(); // every line was handled; the transport is still open
            var busyWithTheTransportOpen = session.IsBusy;
            transport.Close();
            await reading;

            Assert.Equal(1, results);
            Assert.False(busyAtTheLastLine);
            Assert.False(busyWithTheTransportOpen);
        }

        [Fact]
        public async Task Lines_not_read_yet_when_the_transport_tells_its_end_are_still_handed_out()
        {
            // the process transport tells its end when the claude ends, with its last lines still to be read
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new SendUserMessage("one"));
            transport.Enqueue(Init);
            transport.Enqueue(Result);
            transport.Raise(TransportState.Closed);
            transport.Close();

            var events = await Drain(session);

            Assert.Single(events.OfType<SessionStarted>());
            Assert.Single(events.OfType<TurnCompleted>());
            Assert.False(session.IsBusy);
            Assert.Equal(TransportState.Closed, session.TransportState);
        }

        [Fact]
        public async Task A_queued_message_that_gets_its_own_turn_makes_the_session_busy_again()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new SendUserMessage("one"));
            await session.SendAsync(new SendUserMessage("two"));
            transport.Enqueue(Result); // the end of the first turn
            transport.Enqueue(Init);   // the claude starts on the message that waited
            transport.Enqueue(Result);
            transport.Close();

            var busy = new List<bool>();
            await foreach (var _ in session.ReadEventsAsync()) busy.Add(session.IsBusy);

            Assert.Equal(new[] { false, true, false }, busy);
        }

        [Fact]
        public async Task A_message_that_cannot_be_sent_while_a_turn_runs_leaves_the_session_busy()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new SendUserMessage("one"));
            transport.FailNextSend = true;

            await Assert.ThrowsAsync<IOException>(() => session.SendAsync(new SendUserMessage("two")));

            Assert.True(session.IsBusy); // the first turn is still running
        }

        [Fact]
        public async Task An_init_with_no_open_turn_opens_one()
        {
            // a message that came through Remote Control: this side sent nothing, the claude starts a turn
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(Init);
            transport.Enqueue(Result);
            transport.Close();

            var busyAtEachEvent = new List<bool>();
            await foreach (var _ in session.ReadEventsAsync()) busyAtEachEvent.Add(session.IsBusy);

            Assert.Equal(new[] { true, false }, busyAtEachEvent);
        }

        [Fact]
        public async Task A_result_with_no_open_turn_does_not_go_negative()
        {
            // an interrupt with the session idle also brings a result
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(Result);
            transport.Enqueue(Result);
            transport.Close();

            var seen = 0;
            await foreach (var e in session.ReadEventsAsync())
            {
                if (!(e is TurnCompleted)) continue;
                seen++;
                Assert.False(session.IsBusy);
                if (seen == 1)
                {
                    await session.SendAsync(new SendUserMessage("next")); // one message still makes it busy
                    Assert.True(session.IsBusy);
                }
            }
            Assert.Equal(2, seen);
        }

        [Fact]
        public async Task A_message_that_cannot_be_sent_does_not_leave_the_session_busy()
        {
            var transport = new ScriptedTransport { FailNextSend = true };
            await using var session = new ClaudeSession(transport);

            await Assert.ThrowsAsync<IOException>(() => session.SendAsync(new SendUserMessage("hi")));

            Assert.False(session.IsBusy);
            Assert.Empty(transport.Sent);
        }

        [Fact]
        public async Task State_changed_is_raised_when_busy_changes()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            var busyAtEachChange = new List<bool>();
            session.StateChanged += (_, _) => busyAtEachChange.Add(session.IsBusy);

            await session.SendAsync(new SendUserMessage("hi"));
            transport.Enqueue(Result);
            transport.Close();
            await Drain(session);

            Assert.True(busyAtEachChange.First());
            Assert.False(busyAtEachChange.Last());
        }

        [Fact]
        public async Task The_state_of_the_transport_is_followed()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            var raised = 0;
            session.StateChanged += (_, _) => raised++;
            Assert.Equal(TransportState.Open, session.TransportState);

            transport.Raise(TransportState.Dropped);
            Assert.Equal(TransportState.Dropped, session.TransportState);
            transport.Raise(TransportState.Open);
            Assert.Equal(TransportState.Open, session.TransportState);

            Assert.Equal(2, raised);
        }

        // ---------------------------------------------------------------- permissions

        [Fact]
        public async Task A_permission_request_is_pending_until_answered()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(Init);
            transport.Enqueue(CanUseTool("req_1", "toolu_1"));
            transport.Close();

            await foreach (var e in session.ReadEventsAsync())
            {
                if (!(e is PermissionRequested request)) continue;
                Assert.Equal("req_1", Assert.Single(session.PendingPermissions).RequestId);

                Assert.True(await session.SendAsync(new AnswerPermission(request.RequestId, PermissionDecision.Allow)));

                Assert.Empty(session.PendingPermissions);
            }
        }

        [Fact]
        public async Task An_answer_goes_to_the_transport_as_the_command_it_is()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(CanUseTool("req_1", "toolu_1"));
            transport.Close();

            await foreach (var e in session.ReadEventsAsync())
                if (e is PermissionRequested)
                    await session.SendAsync(new AnswerPermission("req_1", PermissionDecision.Deny, "not this file"));

            // the session adds nothing: the side that holds the process fills the input in
            Assert.Equal(new AnswerPermission("req_1", PermissionDecision.Deny, "not this file"), Assert.Single(transport.Sent));
        }

        [Fact]
        public async Task An_answer_to_a_request_that_is_not_pending_sends_nothing()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(CanUseTool("req_1", "toolu_1"));
            transport.Close();

            Assert.False(await session.SendAsync(new AnswerPermission("never_asked", PermissionDecision.Allow)));
            await foreach (var e in session.ReadEventsAsync())
            {
                if (!(e is PermissionRequested)) continue;
                Assert.True(await session.SendAsync(new AnswerPermission("req_1", PermissionDecision.Allow)));
                Assert.False(await session.SendAsync(new AnswerPermission("req_1", PermissionDecision.Allow)));   // the second answer
                Assert.False(await session.SendAsync(new AnswerPermission("req_1", PermissionDecision.Deny)));
            }

            Assert.Single(transport.Sent);
        }

        [Fact]
        public async Task A_wrong_answer_throws_and_sends_nothing()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue("{\"type\":\"control_request\",\"request_id\":\"req_q\",\"request\":{\"subtype\":\"can_use_tool\"," +
                "\"tool_name\":\"AskUserQuestion\",\"tool_use_id\":\"toolu_q\",\"input\":{\"questions\":[{\"question\":\"Which one?\"," +
                "\"options\":[{\"label\":\"A\"},{\"label\":\"B\"}]}]}}}");
            transport.Close();

            await foreach (var e in session.ReadEventsAsync())
            {
                if (!(e is PermissionRequested)) continue;
                var wrong = new AnswerPermission("req_q", PermissionDecision.Allow) { Answers = new[] { new QuestionAnswer("Not asked?", "A") } };
                await Assert.ThrowsAsync<ArgumentException>(() => session.SendAsync(wrong));
                Assert.Empty(transport.Sent);
                Assert.Equal("req_q", Assert.Single(session.PendingPermissions).RequestId);

                var right = new AnswerPermission("req_q", PermissionDecision.Allow) { Answers = new[] { new QuestionAnswer("Which one?", "B") } };
                Assert.True(await session.SendAsync(right));
                Assert.Equal(right, Assert.Single(transport.Sent));
                Assert.Empty(session.PendingPermissions);
            }
        }

        [Fact]
        public async Task A_request_the_claude_resolves_by_itself_cannot_be_answered()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(CanUseTool("req_1", "toolu_1"));
            transport.Enqueue("{\"type\":\"control_cancel_request\",\"request_id\":\"req_1\"}");
            transport.Enqueue(CanUseTool("req_2", "toolu_2"));
            transport.Enqueue(Result);
            transport.Close();

            await foreach (var e in session.ReadEventsAsync())
            {
                if (e is PermissionCancelled)
                    Assert.False(await session.SendAsync(new AnswerPermission("req_1", PermissionDecision.Allow)));
                if (e is TurnCompleted)
                    Assert.False(await session.SendAsync(new AnswerPermission("req_2", PermissionDecision.Allow)));
            }

            Assert.Empty(transport.Sent);
        }

        // ---------------------------------------------------------------- control

        [Fact]
        public async Task A_control_command_gets_a_request_id_from_the_session()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);

            Assert.True(await session.SendAsync(new SetPermissionMode("plan")));
            Assert.True(await session.SendAsync(new SetModel("opus") { RequestId = "mine" })); // the caller's id is not used

            var first = Assert.IsType<SetPermissionMode>(transport.Sent[0]);
            Assert.Equal("plan", first.Mode);
            Assert.Matches("^[0-9a-f]{32}$", first.RequestId);
            var second = Assert.IsType<SetModel>(transport.Sent[1]);
            Assert.Matches("^[0-9a-f]{32}$", second.RequestId);
            Assert.NotEqual(first.RequestId, second.RequestId);
        }

        [Fact]
        public async Task A_control_command_tells_the_request_id_it_got()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);

            Assert.True(await session.SendAsync(new StopTask("t1"), out var id));

            Assert.Matches("^[0-9a-f]{32}$", id);
            Assert.Equal(id, SentId(transport));
            transport.Enqueue(Success(id!));
            transport.Close();
            var replied = Assert.Single((await Drain(session)).OfType<ControlReplied>());
            Assert.Equal(id, replied.Command.RequestId);
            Assert.Equal("t1", Assert.IsType<StopTask>(replied.Command).TaskId);
        }

        [Fact]
        public async Task The_request_id_is_known_while_the_command_is_still_on_its_way()
        {
            var pipe = new TaskCompletionSource<bool>();
            var transport = new ScriptedTransport { SendGate = pipe.Task };
            await using var session = new ClaudeSession(transport);

            var sending = session.SendAsync(new GetTaskOutput("t1"), out var id); // not awaited: an event handler cannot

            Assert.False(sending.IsCompleted);
            Assert.Matches("^[0-9a-f]{32}$", id);
            Assert.Equal(id, SentId(transport));
            pipe.SetResult(true);
            Assert.True(await sending);
        }

        [Fact]
        public async Task A_closed_session_gives_no_request_id()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Close();
            await Drain(session);

            Assert.False(await session.SendAsync(new StopTask("t1"), out var id));

            Assert.Null(id);
            Assert.Empty(transport.Sent);
        }

        [Fact]
        public async Task The_request_id_of_a_command_that_could_not_be_sent_answers_to_nothing()
        {
            var transport = new ScriptedTransport { FailNextSend = true };
            await using var session = new ClaudeSession(transport);
            string? id = null;

            await Assert.ThrowsAsync<IOException>(() => session.SendAsync(new StopTask("t1"), out id));

            Assert.NotNull(id); // it was made before the pipe broke
            transport.Enqueue(Success(id!));
            transport.Close();
            Assert.Empty((await Drain(session)).OfType<ControlReplied>());
        }

        [Fact]
        public async Task No_control_command_is_an_argument_error_at_once()
        {
            await using var session = new ClaudeSession(new ScriptedTransport());

            // thrown by the call itself, not kept in the task: nothing was made that could be awaited
            var error = Record.Exception(() => { _ = session.SendAsync(null!, out _); });

            Assert.Equal("command", Assert.IsType<ArgumentNullException>(error).ParamName);
        }

        [Fact]
        public async Task The_mode_is_confirmed_only_by_the_reply()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(Init);
            await session.SendAsync(new SetPermissionMode("plan"));
            await session.SendAsync(new SetModel("sonnet"));
            Assert.Null(session.PermissionMode); // asked, not confirmed
            transport.Enqueue(Success(SentId(transport, 0)));
            transport.Enqueue(Success(SentId(transport, 1)));
            transport.Close();

            var modes = new List<string?>();
            await foreach (var e in session.ReadEventsAsync())
                if (e is SessionStarted || e is ControlReplied) modes.Add(session.PermissionMode + "/" + session.Model);

            Assert.Equal(new[] { "default/claude-opus-5-5", "plan/claude-opus-5-5", "plan/sonnet" }, modes);
        }

        [Fact]
        public async Task The_reply_to_a_stop_task_comes_with_the_command_sent()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(Init);
            await session.SendAsync(new StopTask("t1"));
            transport.Enqueue(Success(SentId(transport)));
            transport.Close();

            var events = await Drain(session);

            var replied = Assert.Single(events.OfType<ControlReplied>());
            Assert.Equal("t1", Assert.IsType<StopTask>(replied.Command).TaskId);
            Assert.False(replied.Reply.IsError);
        }

        [Fact]
        public async Task An_error_reply_confirms_nothing()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(Init);
            await session.SendAsync(new SetPermissionMode("auto"));
            transport.Enqueue(Error(SentId(transport)));
            transport.Close();

            var events = await Drain(session);

            Assert.Equal("default", session.PermissionMode);
            var replied = Assert.Single(events.OfType<ControlReplied>());
            Assert.True(replied.Reply.IsError);
            Assert.Equal("not now", replied.Reply.Error);
        }

        [Fact]
        public async Task The_reply_comes_back_with_its_command()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new GetContextUsage());
            var id = SentId(transport);
            transport.Enqueue(Success(id));
            transport.Close();

            var events = await Drain(session);

            var acknowledged = events.FindIndex(e => e is ControlAcknowledged);
            Assert.True(acknowledged >= 0);
            var replied = Assert.IsType<ControlReplied>(events[acknowledged + 1]); // right after the reply itself
            Assert.Equal(id, Assert.IsType<GetContextUsage>(replied.Command).RequestId);
            Assert.Same(events[acknowledged], replied.Reply);
        }

        [Fact]
        public async Task A_reply_that_arrives_before_the_send_returns_is_still_matched()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            var reading = Task.Run(() => Drain(session));
            transport.WaitForReader();
            transport.OnSend = command =>
            {
                // the claude answers at once: the reply is read and handled while SendAsync is still running
                transport.Enqueue(Success(((ControlCommand)command).RequestId!));
                transport.WaitForReader();
            };

            await session.SendAsync(new SetPermissionMode("plan"));
            transport.OnSend = null;

            Assert.Equal("plan", session.PermissionMode);
            transport.Close();
            Assert.Single((await reading).OfType<ControlReplied>());
        }

        [Fact]
        public async Task A_reply_nobody_here_asked_for_passes_through_alone()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue(Success("someone_elses"));
            transport.Close();

            var events = await Drain(session);

            Assert.Equal("someone_elses", Assert.Single(events.OfType<ControlAcknowledged>()).RequestId);
            Assert.Empty(events.OfType<ControlReplied>());
        }

        [Fact]
        public async Task A_control_command_that_cannot_be_sent_is_forgotten()
        {
            var transport = new ScriptedTransport { FailNextSend = true };
            await using var session = new ClaudeSession(transport);
            await Assert.ThrowsAsync<IOException>(() => session.SendAsync(new SetPermissionMode("plan")));

            await session.SendAsync(new SetPermissionMode("acceptEdits"));
            transport.Enqueue(Success(SentId(transport)));
            transport.Close();
            var events = await Drain(session);

            Assert.Equal("acceptEdits", session.PermissionMode);
            Assert.Single(events.OfType<ControlReplied>());
        }

        [Fact]
        public async Task An_interrupt_ends_with_the_result_of_the_interrupted_turn()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new SendUserMessage("one"));
            await session.SendAsync(new SendUserMessage("two"));
            await session.SendAsync(new Interrupt());
            // the reply tells what is still queued; the stream tells when each turn starts and ends
            transport.Enqueue(Success(SentId(transport), "{\"still_queued\":[\"two\"]}"));
            transport.Enqueue(Result); // the interrupted turn
            transport.Enqueue(Init);   // the message still queued starts its own
            transport.Enqueue(Result);
            transport.Close();

            var busy = new List<bool>();
            await foreach (var e in session.ReadEventsAsync())
                if (e is ControlReplied || e is TurnCompleted || e is SessionStarted) busy.Add(session.IsBusy);

            Assert.Equal(new[] { true, false, true, false }, busy);
        }

        // ---------------------------------------------------------------- robustness

        [Fact]
        public async Task A_line_that_is_not_an_event_does_not_stop_the_session()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Enqueue("");
            transport.Enqueue("not json");
            transport.Enqueue("{\"type\":\"future_type\"}");
            transport.Enqueue("{\"type\":\"assistant\",\"mess");
            transport.Enqueue("\u001b[2K{\"type\":\"system\",\"subtype\":\"init\",\"session_id\":\"s1\"}");
            transport.Enqueue(Result);
            transport.Close();

            var events = await Drain(session);

            Assert.Equal("s1", session.SessionId);
            Assert.IsType<TurnCompleted>(events.Last());
        }

        [Fact]
        public async Task When_the_transport_closes_mid_turn_the_session_is_idle_with_nothing_pending()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new SendUserMessage("hi"));
            await session.SendAsync(new GetSettings());
            var asked = SentId(transport);
            transport.Enqueue(CanUseTool("req_1", "toolu_1"));
            transport.Close(); // the process died: no result, no answer

            var lastBusy = false;
            await foreach (var _ in session.ReadEventsAsync()) lastBusy = session.IsBusy;

            Assert.True(lastBusy); // busy up to the last line
            Assert.False(session.IsBusy);
            Assert.Empty(session.PendingPermissions);
            Assert.Equal(TransportState.Closed, session.TransportState);
            Assert.False(await session.SendAsync(new AnswerPermission("req_1", PermissionDecision.Allow)));
            Assert.Equal(2, transport.Sent.Count);
            Assert.NotNull(asked);
        }

        [Fact]
        public async Task The_events_are_read_only_once()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Close();
            await Drain(session);

            await Assert.ThrowsAsync<InvalidOperationException>(() => Drain(session));
        }

        [Fact]
        public async Task Null_arguments_are_rejected()
        {
            Assert.Throws<ArgumentNullException>(() => new ClaudeSession(null!));
            await using var session = new ClaudeSession(new ScriptedTransport());
            await Assert.ThrowsAsync<ArgumentNullException>(() => session.SendAsync(null!));
        }

        [Fact]
        public async Task A_read_that_throws_leaves_the_session_closed_and_idle()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new SendUserMessage("hi"));
            transport.Enqueue(CanUseTool("req_1", "toolu_1"));
            var seen = 0;

            var failure = await Assert.ThrowsAsync<IOException>(async () =>
            {
                await foreach (var _ in session.ReadEventsAsync())
                {
                    seen++;
                    transport.FailNextReceive = true; // the pipe breaks on the next read
                }
            });

            Assert.Equal("The pipe is broken.", failure.Message); // what the transport threw goes up as it is
            Assert.Equal(1, seen);
            Assert.False(session.IsBusy);
            Assert.Empty(session.PendingPermissions);
            Assert.Equal(TransportState.Closed, session.TransportState);
        }

        [Fact]
        public async Task A_cancelled_read_keeps_the_state_as_it_was()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            await session.SendAsync(new SendUserMessage("hi"));
            using var cancelled = new System.Threading.CancellationTokenSource();
            cancelled.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await foreach (var _ in session.ReadEventsAsync(cancelled.Token))
                {
                }
            });

            Assert.True(session.IsBusy); // a cancelled read says nothing about the claude
            Assert.Equal(TransportState.Open, session.TransportState);
        }

        [Fact]
        public async Task A_command_after_the_transport_closed_is_not_sent_and_does_not_make_the_session_busy()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            transport.Close();
            await Drain(session);

            Assert.False(await session.SendAsync(new SendUserMessage("too late")));
            Assert.False(await session.SendAsync(new Interrupt()));

            Assert.False(session.IsBusy);
            Assert.Empty(transport.Sent);
        }

        [Fact]
        public async Task A_message_after_a_recording_ended_does_not_make_the_session_busy()
        {
            await using var session = new ClaudeSession(new ReplayTransport(FixtureFiles.StreamLines("edit")));
            await Drain(session);

            Assert.False(await session.SendAsync(new SendUserMessage("anyone there?")));

            Assert.False(session.IsBusy);
        }

        [Fact]
        public async Task A_subscriber_that_throws_stops_neither_the_send_nor_the_reading()
        {
            var transport = new ScriptedTransport();
            await using var session = new ClaudeSession(transport);
            var raised = 0;
            session.StateChanged += (_, _) =>
            {
                raised++;
                throw new InvalidOperationException("a subscriber with a bug");
            };

            Assert.True(await session.SendAsync(new SendUserMessage("hi")));
            transport.Enqueue(CanUseTool("req_1", "toolu_1"));
            transport.Enqueue(Result);
            transport.Close();
            var events = await Drain(session);

            Assert.IsType<SendUserMessage>(Assert.Single(transport.Sent)); // the message went
            Assert.IsType<TurnCompleted>(events.Last());                   // and the events kept coming
            Assert.True(raised >= 3);
        }

        // ---------------------------------------------------------------- recordings

        public static IEnumerable<object[]> Scenarios => FixtureFiles.Scenarios.Select(s => new object[] { s });

        [Theory]
        [MemberData(nameof(Scenarios))]
        public async Task Every_recording_plays_to_the_end(string scenario)
        {
            await using var session = new ClaudeSession(new ReplayTransport(FixtureFiles.StreamLines(scenario)));

            // the state right after the last line, before the end of the recording resets it
            var events = 0;
            var busyAtTheLastLine = true;
            var pendingAtTheLastLine = -1;
            await foreach (var _ in session.ReadEventsAsync())
            {
                events++;
                busyAtTheLastLine = session.IsBusy;
                pendingAtTheLastLine = session.PendingPermissions.Count;
            }

            Assert.True(events > 0);
            Assert.False(string.IsNullOrEmpty(session.SessionId));
            Assert.False(busyAtTheLastLine, scenario + " ends with a turn open");
            Assert.Equal(0, pendingAtTheLastLine);
        }
    }
}
