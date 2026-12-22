using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace ClaudeCliProtocol.Tests
{
    /// <summary>The questions of an <c>AskUserQuestion</c> request, read from its <c>input</c>.</summary>
    public class AskUserQuestionTests
    {
        private static JsonElement Input(string json)
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.Clone();
        }

        [Fact]
        public void The_questions_are_read_in_order_with_their_options()
        {
            var questions = AskUserQuestion.ReadQuestions(Input(@"{""questions"":[
                {""question"":""Which library?"",""header"":""Library"",""multiSelect"":false,""options"":[
                    {""label"":""Alpha"",""description"":""The first one"",""preview"":""alpha()""},
                    {""label"":""Beta"",""description"":""The second one""},
                    {""label"":""Gamma"",""description"":""The third one"",""preview"":""gamma()""}]},
                {""question"":""Which checks?"",""header"":""Checks"",""multiSelect"":true,""options"":[
                    {""label"":""Lint"",""description"":""Style""},
                    {""label"":""Tests"",""description"":""Behaviour""}]}]}"));

            Assert.NotNull(questions);
            Assert.Equal(2, questions!.Count);

            var first = questions[0];
            Assert.Equal("Which library?", first.Question);
            Assert.Equal("Library", first.Header);
            Assert.False(first.MultiSelect);
            Assert.Equal(new[] { "Alpha", "Beta", "Gamma" }, first.Options.Select(o => o.Label));
            Assert.Equal(new[] { "The first one", "The second one", "The third one" }, first.Options.Select(o => o.Description));
            Assert.Equal(new[] { "alpha()", null, "gamma()" }, first.Options.Select(o => o.Preview));

            var second = questions[1];
            Assert.Equal("Which checks?", second.Question);
            Assert.Equal("Checks", second.Header);
            Assert.True(second.MultiSelect);
            Assert.Equal(new[] { "Lint", "Tests" }, second.Options.Select(o => o.Label));
            Assert.All(second.Options, o => Assert.Null(o.Preview));
        }

        [Fact]
        public void What_is_missing_takes_its_default()
        {
            var questions = AskUserQuestion.ReadQuestions(Input(@"{""questions"":[
                {""question"":""No header, no flag"",""options"":[{""label"":""A""}]},
                {""question"":""Flag that is not a boolean"",""header"":7,""multiSelect"":""true"",""options"":[{""label"":""A""}]},
                {""question"":""Blank preview"",""options"":[{""label"":""A"",""description"":5,""preview"":""  \n ""}]},
                {""question"":""No options""}]}"));

            Assert.NotNull(questions);
            Assert.Equal(4, questions!.Count);
            Assert.Equal("", questions[0].Header);
            Assert.False(questions[0].MultiSelect);
            Assert.Null(questions[0].Options[0].Description);
            Assert.Null(questions[0].Options[0].Preview);
            Assert.Equal("", questions[1].Header);
            Assert.False(questions[1].MultiSelect);
            Assert.Null(questions[2].Options[0].Description);
            Assert.Null(questions[2].Options[0].Preview);
            Assert.Empty(questions[3].Options);
        }

        [Fact]
        public void The_texts_come_back_as_they_were_sent()
        {
            var questions = AskUserQuestion.ReadQuestions(Input(
                @"{""questions"":[{""question"":"" Why? "",""header"":"" H "",""options"":[{""label"":"" A "",""description"":"" d "",""preview"":"" p ""}]}]}"));

            var question = Assert.Single(questions!);
            Assert.Equal(" Why? ", question.Question);
            Assert.Equal(" H ", question.Header);
            var option = Assert.Single(question.Options);
            Assert.Equal(" A ", option.Label);
            Assert.Equal(" d ", option.Description);
            Assert.Equal(" p ", option.Preview);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("[]")]
        [InlineData("{}")]
        [InlineData(@"{""questions"":{}}")]
        [InlineData(@"{""questions"":[]}")]
        [InlineData(@"{""questions"":[1]}")]
        [InlineData(@"{""questions"":[{""header"":""H"",""options"":[]}]}")]
        [InlineData(@"{""questions"":[{""question"":""Same?""},{""question"":""Same?""}]}")]
        [InlineData(@"{""questions"":[{""question"":""Q"",""options"":{}}]}")]
        [InlineData(@"{""questions"":[{""question"":""Q"",""options"":[{""description"":""no label""}]}]}")]
        [InlineData(@"{""questions"":[{""question"":""Q"",""options"":[{""label"":""""}]}]}")]
        [InlineData(@"{""questions"":[{""question"":""Q"",""options"":[{""label"":""  ""}]}]}")]
        [InlineData(@"{""questions"":[{""question"":""Q"",""options"":[{""label"":3}]}]}")]
        [InlineData(@"{""questions"":[{""question"":""Q"",""options"":[5]}]}")]
        [InlineData(@"{""questions"":[{""question"":3}]}")]
        [InlineData(@"{""questions"":[{""question"":""""}]}")]
        [InlineData(@"{""questions"":[{""question"":"" ""}]}")]
        [InlineData(@"{""questions"":[{""question"":""Q\ud800""}]}")]
        [InlineData(@"{""questions"":[{""question"":""Q"",""options"":[{""label"":""A\udc00""}]}]}")]
        public void Questions_that_cannot_be_read_give_null(string? json)
        {
            var input = json == null ? default : Input(json);
            Assert.Null(AskUserQuestion.ReadQuestions(input));
        }

        [Theory]
        [MemberData(nameof(Joins))]
        public void An_answer_joins_the_labels_and_the_typed_text(string[] labels, string? typed, string expected)
        {
            Assert.Equal(expected, AskUserQuestion.JoinAnswer(labels, typed));
        }

        public static TheoryData<string[], string?, string> Joins => new TheoryData<string[], string?, string>
        {
            { new[] { "Lint", "Unit tests" }, null, "Lint, Unit tests" },
            { new string[0], "  my text ", "  my text " },
            { new[] { "A" }, "   ", "A" },
            { new[] { "A", "B" }, "free", "A, B, free" },
            { new string[0], null, "" },
        };

        [Fact]
        public void A_header_description_or_preview_with_a_lone_surrogate_is_not_text()
        {
            var questions = AskUserQuestion.ReadQuestions(Input(@"{""questions"":[{""question"":""Q"",""header"":""H\ud800"",""options"":[
                {""label"":""A"",""description"":""D\ud800"",""preview"":""P\ud800""}]}]}"));

            var question = Assert.Single(questions!);
            Assert.Equal("", question.Header);
            var option = Assert.Single(question.Options);
            Assert.Null(option.Description);
            Assert.Null(option.Preview);
        }

        private static AskedQuestion Asked(string question, bool multiSelect = false, params string[] labels) =>
            new AskedQuestion(question, "", multiSelect, labels.Select(l => new QuestionOption(l, null, null)).ToList());

        private static readonly IReadOnlyList<AskedQuestion> Two = new[]
        {
            Asked("Which database should the demo use?", false, "PostgreSQL", "SQLite"),
            Asked("Which checks should run on each commit?", true, "Lint", "Unit tests"),
        };

        [Fact]
        public void A_result_answered_with_options_gives_its_pairs()
        {
            var result = AskUserQuestion.ReadResult(
                "Your questions have been answered: \"Which database should the demo use?\"=\"PostgreSQL\", \"Which checks should run on each commit?\"=\"Lint, Unit tests\". You can now continue with these answers in mind.", Two);

            Assert.Equal(QuestionOutcome.AnsweredWithOptions, result.Outcome);
            Assert.Equal(new[]
            {
                new QuestionAnswer("Which database should the demo use?", "PostgreSQL"),
                new QuestionAnswer("Which checks should run on each commit?", "Lint, Unit tests"),
            }, result.Answers);
        }

        [Fact]
        public void A_result_answered_in_words_gives_its_pairs()
        {
            var questions = new[] { Asked("What should the release be called?") };
            var result = AskUserQuestion.ReadResult(
                "The user answered: \"What should the release be called?\"=\"Call it Granite, after the rock.\". Read the answers carefully \u2014 they may request clarification, changes, or that you not proceed \u2014 and follow what they actually say.", questions);

            Assert.Equal(QuestionOutcome.AnsweredInWords, result.Outcome);
            Assert.Equal(new[] { new QuestionAnswer("What should the release be called?", "Call it Granite, after the rock.") }, result.Answers);
        }

        [Fact]
        public void The_other_kinds_of_result()
        {
            var notAnswered = AskUserQuestion.ReadResult("  The user did not answer the questions.\n", Two);
            Assert.Equal(QuestionOutcome.NotAnswered, notAnswered.Outcome);
            Assert.Empty(notAnswered.Answers!);

            var responded = AskUserQuestion.ReadResult("The user responded: go on", Two);
            Assert.Equal(QuestionOutcome.Responded, responded.Outcome);
            Assert.Null(responded.Answers);

            foreach (var text in new string?[] { "something else", "", null })
            {
                var other = AskUserQuestion.ReadResult(text, Two);
                Assert.Equal(QuestionOutcome.Other, other.Outcome);
                Assert.Null(other.Answers);
            }
        }

        [Fact]
        public void A_question_with_quotes_is_still_read()
        {
            var result = AskUserQuestion.ReadResult("The user answered: \"Use \"a\" or \"b\"?\"=\"b\". Read it.", new[] { Asked("Use \"a\" or \"b\"?") });

            Assert.Equal(QuestionOutcome.AnsweredInWords, result.Outcome);
            Assert.Equal(new[] { new QuestionAnswer("Use \"a\" or \"b\"?", "b") }, result.Answers);
        }

        [Theory]
        [InlineData("The user answered: \"Q?\"=\"has \"R?\"=\"inside\"\", \"R?\"=\"B\".")] // a mark of another question inside an answer
        [InlineData("The user answered: stray \"Q?\"=\"A\".")]                               // text before the first mark
        [InlineData("The user answered: nothing to see here")]                                // no mark
        [InlineData("The user answered: \"Q?\"=\"A\", \"Q?\"=\"B\".")]                        // the same mark twice
        [InlineData("The user answered: \"Q?\"=\"A\" \"R?\"=\"B\".")]                         // no ", " before the next mark
        [InlineData("The user answered: \"R?\"=\"B\", \"Q?\"=\"A")]                            // no closing quote
        public void What_cannot_be_deciphered_has_no_pairs(string text)
        {
            var result = AskUserQuestion.ReadResult(text, new[] { Asked("Q?"), Asked("R?") });
            Assert.Equal(QuestionOutcome.AnsweredInWords, result.Outcome);
            Assert.Null(result.Answers);
        }

        [Fact]
        public void A_result_with_no_questions_has_no_pairs()
        {
            var text = "Your questions have been answered: \"Q?\"=\"A\".";
            Assert.Null(AskUserQuestion.ReadResult(text, null).Answers);
            Assert.Null(AskUserQuestion.ReadResult(text, new AskedQuestion[0]).Answers);
            Assert.Equal(QuestionOutcome.AnsweredWithOptions, AskUserQuestion.ReadResult(text, null).Outcome);
        }

        [Fact]
        public void Annotations_after_an_answer_are_dropped()
        {
            var result = AskUserQuestion.ReadResult(
                "Your questions have been answered: \"Q?\"=\"A\" selected preview:\nX, \"R?\"=\"B\" user notes: hi. You can now continue.",
                new[] { Asked("Q?"), Asked("R?") });

            Assert.Equal(new[] { new QuestionAnswer("Q?", "A"), new QuestionAnswer("R?", "B") }, result.Answers);
        }

        [Fact]
        public void A_question_left_out_has_no_pair()
        {
            var result = AskUserQuestion.ReadResult(
                "Your questions have been answered: \"R?\"=\"B\", \"P?\"=\"C\".",
                new[] { Asked("Q?"), Asked("R?"), Asked("P?") });

            // the first mark found must be at the start; Q? is left out, the others come in the order of the questions
            Assert.Equal(new[] { new QuestionAnswer("R?", "B"), new QuestionAnswer("P?", "C") }, result.Answers);
        }

        [Fact]
        public void Overlapping_marks_have_no_pairs()
        {
            // the second mark starts inside the first one, so the limit of the first falls before its start
            var result = AskUserQuestion.ReadResult("The user answered: \"a\"=\"z\"=\"x\"", new[] { Asked("a"), Asked("=\"z") });
            Assert.Null(result.Answers);
        }

        [Theory]
        [MemberData(nameof(Splits))]
        public void An_answer_is_split_into_labels_and_typed_text(AskedQuestion question, string answer, string[] labels, string? typed)
        {
            var parts = AskUserQuestion.SplitAnswer(question, answer);
            Assert.Equal(labels, parts.Labels);
            Assert.Equal(typed, parts.Typed);
        }

        public static TheoryData<AskedQuestion, string, string[], string?> Splits => new TheoryData<AskedQuestion, string, string[], string?>
        {
            { Asked("Q", false, "Alpha", "Beta"), "Beta", new[] { "Beta" }, null },
            { Asked("Q", false, "Alpha", "Beta"), "Something else", new string[0], "Something else" },
            { Asked("Q", false, "Alpha", "Beta"), "", new string[0], null },
            { Asked("Q", true, "Lint", "Unit tests"), "Lint, Unit tests", new[] { "Lint", "Unit tests" }, null },
            { Asked("Q", true, "Lint", "Unit tests"), "Lint, my own", new[] { "Lint" }, "my own" },
            { Asked("Q", true, "Red, green", "Blue"), "Red, green, Blue", new[] { "Red, green", "Blue" }, null },
            { Asked("Q", true, "Unit", "Unit tests"), "Unit tests, Unit", new[] { "Unit tests", "Unit" }, null },
            { Asked("Q", true, "Lint"), "Lint, Lint", new[] { "Lint" }, null },
            { Asked("Q", true, "Lint"), "", new string[0], null },
            { Asked("Q", true, "Lint"), "only mine, with a comma", new string[0], "only mine, with a comma" },
        };

        [Fact]
        public void The_recorded_question_left_unanswered_reads_as_not_answered()
        {
            var events = FixtureFiles.TranscriptLines("plan-feedback").SelectMany(TranscriptParser.Parse).ToList();
            var use = events.OfType<AssistantBlock>().Select(b => b.Block).OfType<ToolUseBlock>()
                .Single(b => b.Name == AskUserQuestion.ToolName);
            var result = events.OfType<UserBlock>().Select(b => b.Block).OfType<ToolResultBlock>()
                .Single(b => b.ToolUseId == use.Id);

            var read = AskUserQuestion.ReadResult(result.Text, AskUserQuestion.ReadQuestions(use.Input));

            Assert.Equal(QuestionOutcome.NotAnswered, read.Outcome);
            Assert.Empty(read.Answers!);
        }

        /// <summary>A result written piece by piece, with the parts that describe it.</summary>
        private static (string Text, IReadOnlyList<ResultPart> Parts) Written(params (string Kind, string Text)[] pieces) =>
            (string.Concat(pieces.Select(p => p.Text)), pieces.Select(p => new ResultPart(p.Kind, p.Text.Length)).ToList());

        [Fact]
        public void A_question_not_asked_is_noticed_also_when_the_list_repeats_one()
        {
            var (text, parts) = Written(("wording", "The user answered: \""), ("question", "Q?"), ("wording", "\"=\""), ("answer", "A"),
                ("wording", "\", \""), ("question", "X?"), ("wording", "\"=\""), ("answer", "B"), ("wording", "\"."));
            var twice = new[] { Asked("Q?"), Asked("Q?") };
            Assert.Equal(AskUserQuestion.ReadResult(text, twice).Answers, AskUserQuestion.ReadResult(text, twice, parts).Answers);
        }

        /// <summary>Two answers, the first with a note: the quotes of the note are what the text alone cannot tell from the answer's.</summary>
        private static (string Text, IReadOnlyList<ResultPart> Parts) Noted(string first = "A") => Written(
            ("wording", "The user answered: "),
            ("wording", "\""), ("question", "Q?"), ("wording", "\"=\""), ("answer", first), ("wording", "\""),
            ("other", " notes: call it \"demo\" now"), ("wording", ", "),
            ("wording", "\""), ("question", "R?"), ("wording", "\"=\""), ("answer", "B"), ("wording", "\""),
            ("wording", ". Read the answers carefully."));

        private static readonly AskedQuestion[] QandR = { Asked("Q?"), Asked("R?") };

        [Fact]
        public void A_note_with_quotes_stays_out_of_the_answer_when_the_parts_are_there()
        {
            var (text, parts) = Noted();

            var result = AskUserQuestion.ReadResult(text, QandR, parts);

            Assert.Equal(QuestionOutcome.AnsweredInWords, result.Outcome);
            Assert.Equal(new[] { new QuestionAnswer("Q?", "A"), new QuestionAnswer("R?", "B") }, result.Answers);
        }

        [Theory]
        [InlineData("a\u00e7\u00e3o \ud83d\ude80")]  // the lengths count UTF-16 units
        [InlineData("A\", \"R?\"=\"C")]              // an answer that looks like the next pair: the text is not searched
        public void An_answer_is_cut_by_the_lengths_alone(string first)
        {
            var (text, parts) = Noted(first);

            Assert.Equal(first, AskUserQuestion.ReadResult(text, QandR, parts).Answers![0].Answer);
        }

        [Fact]
        public void The_answers_read_by_the_parts_come_in_the_order_of_the_questions()
        {
            var (text, parts) = Noted();

            var result = AskUserQuestion.ReadResult(text, new[] { Asked("R?"), Asked("P?"), Asked("Q?") }, parts);

            Assert.Equal(new[] { new QuestionAnswer("R?", "B"), new QuestionAnswer("Q?", "A") }, result.Answers);
        }

        public static IEnumerable<object?[]> PartsThatDoNotFit()
        {
            var length = PlainText.Length;
            yield return new object?[] { null };
            yield return new object?[] { new ResultPart[0] };
            yield return new object?[] { new[] { new ResultPart("wording", length) } };                                     // no pair
            yield return new object?[] { new[] { new ResultPart("wording", 5) } };                                          // too short
            yield return new object?[] { new[] { new ResultPart("wording", length), new ResultPart("other", 1) } };         // too long
            yield return new object?[] { new[] { new ResultPart("wording", length), new ResultPart("answer", int.MaxValue), // an int would
                                                 new ResultPart("answer", int.MaxValue), new ResultPart("answer", 2) } };   // wrap to the length
            yield return new object?[] { new[] { new ResultPart("wording", length + 1), new ResultPart("wording", -1) } };  // a negative length
            yield return new object?[] { new[] { new ResultPart("question", 3), new ResultPart("answer", length - 3) } };   // not a question asked
            yield return new object?[] { new[] { new ResultPart("answer", length) } };                                      // an answer to nothing
        }

        private const string PlainText = "The user answered: \"Q?\"=\"A\", \"R?\"=\"B\". Read it.";

        [Theory]
        [MemberData(nameof(PartsThatDoNotFit))]
        public void Parts_that_do_not_fit_leave_the_reading_to_the_text(ResultPart[]? parts)
        {
            var result = AskUserQuestion.ReadResult(PlainText, QandR, parts);

            Assert.Equal(new[] { new QuestionAnswer("Q?", "A"), new QuestionAnswer("R?", "B") }, result.Answers);
        }

        [Theory]
        [InlineData("question", "Q?", "answer", "B")]      // the same question twice
        [InlineData("question", "R?", "wording", "B")]     // a question with no answer
        [InlineData("wording", "R?", "answer", "B")]       // two answers to one question
        public void Parts_with_a_repeated_or_unpaired_piece_are_not_used(string kind1, string text1, string kind2, string text2)
        {
            var (text, parts) = Written(
                ("wording", "The user answered: \""), ("question", "Q?"), ("wording", "\"=\""), ("answer", "A"), ("wording", "\", \""),
                (kind1, text1), ("wording", "\"=\""), (kind2, text2), ("wording", "\". Read it."));

            Assert.Equal(AskUserQuestion.ReadResult(text, QandR).Answers, AskUserQuestion.ReadResult(text, QandR, parts).Answers);
        }

        [Fact]
        public void The_kind_of_result_still_comes_from_the_text()
        {
            var (text, parts) = Written(("wording", "The user responded: "), ("response", "go on"));
            var responded = AskUserQuestion.ReadResult(text, QandR, parts);
            Assert.Equal(QuestionOutcome.Responded, responded.Outcome);
            Assert.Null(responded.Answers);

            var (noted, notedParts) = Noted();
            Assert.Null(AskUserQuestion.ReadResult(noted, null, notedParts).Answers);
            Assert.Null(AskUserQuestion.ReadResult(noted, new AskedQuestion[0], notedParts).Answers);
        }

        private static List<ClaudeEvent> Recorded(string source, string scenario)
        {
            if (source == "transcript")
                return FixtureFiles.TranscriptLines(scenario).SelectMany(TranscriptParser.Parse).ToList();
            var parser = new StreamJsonParser();
            return FixtureFiles.StreamLines(scenario).SelectMany(l => parser.Parse(l)).ToList();
        }

        private static (ToolUseBlock Use, ToolResultBlock Result) AskAndResult(List<ClaudeEvent> events)
        {
            var use = events.OfType<AssistantBlock>().Select(b => b.Block).OfType<ToolUseBlock>()
                .Single(b => b.Name == AskUserQuestion.ToolName);
            var result = events.OfType<UserBlock>().Select(b => b.Block).OfType<ToolResultBlock>()
                .Single(b => b.ToolUseId == use.Id);
            return (use, result);
        }

        public static IEnumerable<object[]> Sources => new[] { new object[] { "stream" }, new object[] { "transcript" } };

        [Theory]
        [MemberData(nameof(Sources))]
        public void The_recorded_answers_are_read_back(string source)
        {
            var (use, result) = AskAndResult(Recorded(source, "question-answered"));
            var questions = AskUserQuestion.ReadQuestions(use.Input)!;
            var read = AskUserQuestion.ReadResult(result.Text, questions);

            Assert.Equal(QuestionOutcome.AnsweredWithOptions, read.Outcome);
            Assert.Equal(new[]
            {
                new QuestionAnswer("Which database should the demo use?", "PostgreSQL"),
                new QuestionAnswer("Which checks should run on each commit?", "Lint, Unit tests"),
            }, read.Answers);
            var parts = AskUserQuestion.SplitAnswer(questions[1], read.Answers![1].Answer);
            Assert.Equal(new[] { "Lint", "Unit tests" }, parts.Labels);
            Assert.Null(parts.Typed);

            var (typedUse, typedResult) = AskAndResult(Recorded(source, "question-typed"));
            var typed = AskUserQuestion.ReadResult(typedResult.Text, AskUserQuestion.ReadQuestions(typedUse.Input));
            Assert.Equal(QuestionOutcome.AnsweredInWords, typed.Outcome);
            Assert.Equal(new[] { new QuestionAnswer("What should the release be called?", "Call it Granite, after the rock.") }, typed.Answers);

            var (_, declined) = AskAndResult(Recorded(source, "question-declined"));
            Assert.True(declined.IsError);
            Assert.Contains(AskUserQuestion.DeclineMessage, declined.Text);
        }

        [Theory]
        [MemberData(nameof(Sources))]
        public void The_recorded_note_stays_out_of_the_answer(string source)
        {
            var (use, result) = AskAndResult(Recorded(source, "question-noted"));
            var questions = AskUserQuestion.ReadQuestions(use.Input)!;
            Assert.NotEmpty(result.Parts);

            var read = AskUserQuestion.ReadResult(result.Text, questions, result.Parts);

            Assert.Equal(QuestionOutcome.AnsweredInWords, read.Outcome);
            Assert.Equal(new[]
            {
                new QuestionAnswer("Which database should the demo use?", "PostgreSQL"),
                new QuestionAnswer("Which checks should run on each commit?", "Lint"),
            }, read.Answers);
            // the text alone takes the note into the answer: this is what the recording is here for
            Assert.StartsWith("PostgreSQL\" notes: ", AskUserQuestion.ReadResult(result.Text, questions).Answers![0].Answer);
        }

        /// <summary>The answers the recorder sends in a scenario of <c>tools/cenarios.json</c>, in the file's order.</summary>
        private static List<QuestionAnswer> RecorderAnswers(string scenario)
        {
            var folder = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (folder != null && !System.IO.File.Exists(System.IO.Path.Combine(folder.FullName, "tools", "cenarios.json")))
                folder = folder.Parent;
            Assert.NotNull(folder);
            using var document = JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(folder!.FullName, "tools", "cenarios.json")));
            var chosen = document.RootElement.EnumerateArray().Single(c => c.GetProperty("id").GetString() == scenario);
            var responder = chosen.GetProperty("respostas")[0].GetProperty("responder");
            return responder.EnumerateObject().Select(p => new QuestionAnswer(p.Name, p.Value.GetString()!)).ToList();
        }

        [Fact]
        public void The_writer_matches_what_the_recorder_sent()
        {
            var requested = Recorded("stream", "question-answered").OfType<PermissionRequested>()
                .Single(r => r.ToolName == AskUserQuestion.ToolName);
            var answers = RecorderAnswers("question-answered");

            var line = StdinWriter.Write(new AnswerPermission(requested.RequestId, PermissionDecision.Allow) { Answers = answers }, requested);

            using var written = JsonDocument.Parse(line);
            var updated = written.RootElement.GetProperty("response").GetProperty("response").GetProperty("updatedInput");
            var inputNames = requested.Input.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Equal(inputNames.Concat(new[] { "answers" }), updated.EnumerateObject().Select(p => p.Name));
            foreach (var name in inputNames)
                Assert.Equal(JsonSerializer.Serialize(requested.Input.GetProperty(name)), JsonSerializer.Serialize(updated.GetProperty(name)));
            Assert.Equal(answers.Select(a => a.Question), updated.GetProperty("answers").EnumerateObject().Select(p => p.Name));
            Assert.Equal(answers.Select(a => a.Answer), updated.GetProperty("answers").EnumerateObject().Select(p => p.Value.GetString()));
        }
    }
}
