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
    }
}
