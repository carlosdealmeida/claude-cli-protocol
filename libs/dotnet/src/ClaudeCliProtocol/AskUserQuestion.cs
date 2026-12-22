using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace ClaudeCliProtocol;

/// <summary>One choice of an asked question: the <paramref name="Label"/> is what an answer carries.</summary>
/// <param name="Label">The short text of the choice, as sent (never empty).</param>
/// <param name="Description">What the choice means, or null when there is none.</param>
/// <param name="Preview">A text to show beside the choice, or null when there is none or it is only blank space.</param>
public sealed record QuestionOption(string Label, string? Description, string? Preview);

/// <summary>One question of an <c>AskUserQuestion</c> request.</summary>
/// <param name="Question">The full text of the question; it is also the key of its answer.</param>
/// <param name="Header">A short title for the question, <c>""</c> when there is none.</param>
/// <param name="MultiSelect">Whether more than one option can be chosen.</param>
/// <param name="Options">The choices, in order; empty when the request sent none.</param>
public sealed record AskedQuestion(string Question, string Header, bool MultiSelect, IReadOnlyList<QuestionOption> Options);

/// <summary>How the claude's result for an <c>AskUserQuestion</c> call reads.</summary>
public enum QuestionOutcome
{
    /// <summary>The user chose from the options (<c>Your questions have been answered: …</c>).</summary>
    AnsweredWithOptions,

    /// <summary>The user answered in words (<c>The user answered: …</c>).</summary>
    AnsweredInWords,

    /// <summary>The user replied in the message box instead (<c>The user responded: …</c>); the text has no pairs.</summary>
    Responded,

    /// <summary>The user did not answer (<c>The user did not answer the questions.</c>).</summary>
    NotAnswered,

    /// <summary>A null or empty text, or any other: nothing is read from it.</summary>
    Other,
}

/// <summary>What <see cref="AskUserQuestion.ReadResult(string?, IReadOnlyList{AskedQuestion}?, IReadOnlyList{ResultPart}?)"/> read.</summary>
/// <param name="Outcome">The kind of result.</param>
/// <param name="Answers">
/// The answers, one per question the text answers, in the order of the questions: empty for
/// <see cref="QuestionOutcome.NotAnswered"/>; null when the kind has none (<see cref="QuestionOutcome.Responded"/>,
/// <see cref="QuestionOutcome.Other"/>) or when the text could not be deciphered.
/// </param>
public sealed record QuestionResult(QuestionOutcome Outcome, IReadOnlyList<QuestionAnswer>? Answers);

/// <summary>An answer taken apart by <see cref="AskUserQuestion.SplitAnswer"/>.</summary>
/// <param name="Labels">The labels of the question's options that the answer holds, in the order they came, each once.</param>
/// <param name="Typed">The text that is not a label, or null when there is none.</param>
public sealed record AnswerParts(IReadOnlyList<string> Labels, string? Typed);

/// <summary>
/// The <c>AskUserQuestion</c> tool of the claude: it asks the user questions through a permission request, and the
/// answers go back inside that request's <c>updatedInput</c>.
/// </summary>
public static class AskUserQuestion
{
    /// <summary>The name of the tool in a permission request.</summary>
    public const string ToolName = "AskUserQuestion";

    /// <summary>The message the claude expects when the user declines to answer (a <c>Deny</c> carries it).</summary>
    public const string DeclineMessage = "The user doesn't want to proceed with this tool use. The tool use was rejected (eg. if it was a file edit, the new_string was NOT written to the file). STOP what you are doing and wait for the user to tell you how to proceed.";

    /// <summary>What goes between the labels of a multiple-choice answer, and before the typed text.</summary>
    public const string AnswerSeparator = ", ";

    /// <summary>The most characters (UTF-16 units) the answers of one request may have together; the claude refuses more.</summary>
    public const int MaxAnswersLength = 32768;

    /// <summary>
    /// Joins the chosen labels, in the order given, with <see cref="AnswerSeparator"/>, and puts the typed text last as
    /// it is (not trimmed). Typed text that is null or only blank space is left out.
    /// </summary>
    public static string JoinAnswer(IEnumerable<string> labels, string? typed)
    {
        if (labels == null) throw new ArgumentNullException(nameof(labels));
        var parts = new List<string>(labels);
        if (!string.IsNullOrWhiteSpace(typed)) parts.Add(typed!);
        return string.Join(AnswerSeparator, parts);
    }

    /// <summary>
    /// The rule for the answers of an <see cref="AnswerPermission"/>: nothing to check without answers. With answers,
    /// the decision must be <see cref="PermissionDecision.Allow"/> and the request one of this tool whose input has
    /// readable questions (<see cref="ReadQuestions"/>) and no <c>answers</c> yet. Each answer names a question of
    /// the input (compared exactly), no question is answered twice, no answer is empty, only blank space or has a
    /// UTF-16 surrogate with no partner (it could not be written as UTF-8), and the
    /// answers together have at most <see cref="MaxAnswersLength"/> characters.
    /// </summary>
    /// <exception cref="ArgumentException">Which rule failed, for the parameter <c>answer</c>.</exception>
    internal static void CheckAnswers(AnswerPermission answer, PermissionRequested request)
    {
        var answers = answer.Answers;
        if (answers.Count == 0) return;
        if (answer.Decision != PermissionDecision.Allow)
            throw new ArgumentException("Answers go only with an Allow.", nameof(answer));
        if (!string.Equals(request.ToolName, ToolName, StringComparison.Ordinal))
            throw new ArgumentException("Answers go only to a request of the " + ToolName + " tool.", nameof(answer));
        var questions = ReadQuestions(request.Input);
        if (questions == null)
            throw new ArgumentException("The request has no readable questions to answer.", nameof(answer));
        if (request.Input.TryGetProperty("answers", out _))
            throw new ArgumentException("The request input already has answers.", nameof(answer));

        var asked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var question in questions) asked.Add(question.Question);
        var answered = new HashSet<string>(StringComparer.Ordinal);
        long length = 0;
        foreach (var item in answers)
        {
            if (item == null || item.Question == null || !asked.Contains(item.Question))
                throw new ArgumentException("An answer names a question the request did not ask.", nameof(answer));
            if (!answered.Add(item.Question))
                throw new ArgumentException("A question is answered twice.", nameof(answer));
            if (string.IsNullOrWhiteSpace(item.Answer))
                throw new ArgumentException("An answer is empty or only blank space.", nameof(answer));
            if (HasLoneSurrogate(item.Answer))
                throw new ArgumentException("An answer has a UTF-16 surrogate with no partner (for example a cut inside an emoji).", nameof(answer));
            length += item.Answer.Length;
        }
        if (length > MaxAnswersLength)
            throw new ArgumentException("The answers together have more than " + MaxAnswersLength + " characters.", nameof(answer));
    }

    private const string AnsweredWithOptionsPrefix = "Your questions have been answered: ";
    private const string AnsweredInWordsPrefix = "The user answered: ";
    private const string RespondedPrefix = "The user responded: ";
    private const string NotAnsweredText = "The user did not answer the questions.";

    /// <summary>
    /// Reads the text of the claude's result for an <c>AskUserQuestion</c> call. It never throws: what cannot be read
    /// is <see cref="QuestionOutcome.Other"/>, or a kind with <c>Answers</c> null. The three answer prefixes are
    /// compared as they come (ordinal, at the very start of the text); only the not-answered sentence is compared
    /// after trimming. The answers are deciphered from the text with the <paramref name="questions"/> of the same
    /// call: each one is found by <c>"question"="</c>, and what follows its closing quote (annotations, the closing
    /// sentence) is dropped. A text that cannot be deciphered (a mark twice, text before the first mark, no mark, a
    /// null or empty list of questions) keeps its kind and has no answers.
    /// <para>
    /// An annotation that has quotes of its own cannot be told from the answer here, and ends up in it. A host that has
    /// the result's parts passes them to <see cref="ReadResult(string?, IReadOnlyList{AskedQuestion}?, IReadOnlyList{ResultPart}?)"/>.
    /// </para>
    /// </summary>
    public static QuestionResult ReadResult(string? text, IReadOnlyList<AskedQuestion>? questions) =>
        ReadResult(text, questions, null);

    /// <summary>
    /// Reads the text of the claude's result as <see cref="ReadResult(string?, IReadOnlyList{AskedQuestion}?)"/> does, and
    /// takes the answers from the <paramref name="parts"/> of the result (<see cref="ToolResultBlock.Parts"/>) when they
    /// fit: each <c>question</c> piece is paired with the <c>answer</c> piece before the next question, and any other piece
    /// (the claude's words, a note) is left out. They fit when their lengths add up to the whole text, and every
    /// question piece is one of the <paramref name="questions"/>, comes once and has one answer. When they do not fit, or
    /// there are none, the answers are deciphered from the text. The kind of result always comes from the text.
    /// </summary>
    public static QuestionResult ReadResult(string? text, IReadOnlyList<AskedQuestion>? questions, IReadOnlyList<ResultPart>? parts)
    {
        if (string.IsNullOrEmpty(text)) return new QuestionResult(QuestionOutcome.Other, null);
        if (string.Equals(text!.Trim(), NotAnsweredText, StringComparison.Ordinal))
            return new QuestionResult(QuestionOutcome.NotAnswered, Array.Empty<QuestionAnswer>());
        if (text.StartsWith(RespondedPrefix, StringComparison.Ordinal))
            return new QuestionResult(QuestionOutcome.Responded, null);
        if (text.StartsWith(AnsweredWithOptionsPrefix, StringComparison.Ordinal))
            return new QuestionResult(QuestionOutcome.AnsweredWithOptions,
                ByParts(text, questions, parts) ?? Decipher(text.Substring(AnsweredWithOptionsPrefix.Length), questions));
        if (text.StartsWith(AnsweredInWordsPrefix, StringComparison.Ordinal))
            return new QuestionResult(QuestionOutcome.AnsweredInWords,
                ByParts(text, questions, parts) ?? Decipher(text.Substring(AnsweredInWordsPrefix.Length), questions));
        return new QuestionResult(QuestionOutcome.Other, null);
    }

    /// <summary>The answers as the parts mark them, in the order of the questions; null when the parts do not fit the text or the questions.</summary>
    private static IReadOnlyList<QuestionAnswer>? ByParts(string text, IReadOnlyList<AskedQuestion>? questions, IReadOnlyList<ResultPart>? parts)
    {
        if (questions == null || questions.Count == 0 || parts == null || parts.Count == 0) return null;
        long total = 0;
        foreach (var part in parts)
        {
            if (part == null || part.Length < 0) return null;
            total += part.Length;
        }
        if (total != text.Length) return null;

        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        string? open = null; // the question whose answer has not come yet
        var position = 0;
        foreach (var part in parts)
        {
            var piece = text.Substring(position, part.Length);
            position += part.Length;
            if (part.Kind == "question")
            {
                if (open != null || answers.ContainsKey(piece)) return null;
                open = piece;
            }
            else if (part.Kind == "answer")
            {
                if (open == null) return null;
                answers.Add(open, piece);
                open = null;
            }
        }
        if (open != null || answers.Count == 0) return null;

        var pairs = new List<QuestionAnswer>();
        foreach (var question in questions)
            if (question?.Question is { } asked && answers.TryGetValue(asked, out var answer))
            {
                pairs.Add(new QuestionAnswer(asked, answer));
                answers.Remove(asked);
            }
        return answers.Count == 0 ? pairs : null; // what is left names a question that is not in the list
    }

    private static IReadOnlyList<QuestionAnswer>? Decipher(string body, IReadOnlyList<AskedQuestion>? questions)
    {
        if (questions == null || questions.Count == 0) return null;

        var found = new List<(int Order, int Start, int MarkLength)>();
        for (var order = 0; order < questions.Count; order++)
        {
            var question = questions[order]?.Question;
            if (question == null) return null;
            var mark = "\"" + question + "\"=\"";
            var start = body.IndexOf(mark, StringComparison.Ordinal);
            if (start < 0) continue;
            if (body.IndexOf(mark, start + 1, StringComparison.Ordinal) >= 0) return null;
            found.Add((order, start, mark.Length));
        }
        if (found.Count == 0) return null;

        found.Sort((a, b) => a.Start.CompareTo(b.Start));
        if (found[0].Start != 0) return null;

        var answers = new Dictionary<int, string>();
        for (var i = 0; i < found.Count; i++)
        {
            var begin = found[i].Start + found[i].MarkLength;
            var limit = body.Length;
            if (i + 1 < found.Count)
            {
                limit = found[i + 1].Start - 2;
                if (limit < begin) return null;
                if (!string.Equals(body.Substring(limit, 2), AnswerSeparator, StringComparison.Ordinal)) return null;
            }
            var end = -1;
            for (var at = limit - 1; at >= begin; at--)
            {
                if (body[at] != '"') continue;
                end = at;
                break;
            }
            if (end < 0) return null;
            answers[found[i].Order] = body.Substring(begin, end - begin);
        }

        var pairs = new List<QuestionAnswer>();
        for (var order = 0; order < questions.Count; order++)
            if (answers.TryGetValue(order, out var answer)) pairs.Add(new QuestionAnswer(questions[order].Question, answer));
        return pairs;
    }

    /// <summary>
    /// Takes an answer apart, the inverse of <see cref="JoinAnswer"/>. A single-choice question: the answer is the
    /// label it equals (ordinal), or else typed text. A multiple-choice question: from the left, the longest label
    /// that is the whole rest or is followed by <see cref="AnswerSeparator"/> is taken (a label already taken is
    /// consumed but not listed again); what is left at the end, if anything, is the typed text. An empty answer has
    /// no labels and no typed text.
    /// </summary>
    public static AnswerParts SplitAnswer(AskedQuestion question, string answer)
    {
        if (question == null) throw new ArgumentNullException(nameof(question));
        if (answer == null) throw new ArgumentNullException(nameof(answer));
        var labels = new List<string>();
        if (answer.Length == 0) return new AnswerParts(labels, null);

        if (!question.MultiSelect)
        {
            if (question.Options.Any(o => string.Equals(o.Label, answer, StringComparison.Ordinal)))
                labels.Add(answer);
            return new AnswerParts(labels, labels.Count == 0 ? answer : null);
        }

        var position = 0;
        while (position < answer.Length)
        {
            string? best = null;
            foreach (var option in question.Options)
            {
                var label = option.Label;
                if (best != null && label.Length <= best.Length) continue;
                if (string.CompareOrdinal(answer, position, label, 0, label.Length) != 0) continue;
                var after = position + label.Length;
                if (after == answer.Length || string.CompareOrdinal(answer, after, AnswerSeparator, 0, AnswerSeparator.Length) == 0)
                    best = label;
            }
            if (best == null) return new AnswerParts(labels, answer.Substring(position));
            if (!labels.Contains(best)) labels.Add(best);
            position += best.Length;
            if (position < answer.Length) position += AnswerSeparator.Length;
        }
        return new AnswerParts(labels, null);
    }

    /// <summary>
    /// Reads the questions out of the <c>input</c> of an <c>AskUserQuestion</c> request, in order. The result is
    /// null when the input cannot be read as a whole, so that no host answers only part of the questions: there is
    /// no <c>questions</c> array or it is empty, an item is not an object, a <c>question</c> or a <c>label</c> is
    /// missing, is not text or is only blank space, two questions have the same text, or <c>options</c> is not an
    /// array. A missing or non-text <c>header</c> is <c>""</c>; a <c>multiSelect</c> that is not <c>true</c> is
    /// false; a <c>description</c> or <c>preview</c> that is not text is null, and so is a <c>preview</c> of only
    /// blank space. The texts come back as they were sent, not trimmed.
    /// </summary>
    public static IReadOnlyList<AskedQuestion>? ReadQuestions(JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object) return null;
        if (!input.TryGetProperty("questions", out var array) || array.ValueKind != JsonValueKind.Array) return null;

        var questions = new List<AskedQuestion>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in array.EnumerateArray())
        {
            var question = ReadQuestion(item);
            if (question == null || !seen.Add(question.Question)) return null;
            questions.Add(question);
        }
        return questions.Count == 0 ? null : questions;
    }

    private static AskedQuestion? ReadQuestion(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object) return null;
        var text = Text(item, "question");
        if (string.IsNullOrWhiteSpace(text)) return null;

        var options = new List<QuestionOption>();
        if (item.TryGetProperty("options", out var array))
        {
            if (array.ValueKind != JsonValueKind.Array) return null;
            foreach (var entry in array.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object) return null;
                var label = Text(entry, "label");
                if (string.IsNullOrWhiteSpace(label)) return null;
                var preview = Text(entry, "preview");
                options.Add(new QuestionOption(label!, Text(entry, "description"),
                    string.IsNullOrWhiteSpace(preview) ? null : preview));
            }
        }

        var multiSelect = item.TryGetProperty("multiSelect", out var flag) && flag.ValueKind == JsonValueKind.True;
        return new AskedQuestion(text!, Text(item, "header") ?? "", multiSelect, options);
    }

    /// <summary>
    /// The property as text, or null when it is missing, is not a JSON string, or is a string that cannot be read as
    /// text (an escaped surrogate with no partner, which makes <c>GetString</c> throw).
    /// </summary>
    internal static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        try
        {
            return value.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Whether the text has a UTF-16 surrogate with no partner, which JSON cannot carry as UTF-8.</summary>
    private static bool HasLoneSurrogate(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (char.IsHighSurrogate(text[i]))
            {
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
                else return true;
            }
            else if (char.IsLowSurrogate(text[i]))
            {
                return true;
            }
        }
        return false;
    }
}
