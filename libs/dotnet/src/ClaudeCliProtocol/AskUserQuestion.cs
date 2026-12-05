using System;
using System.Collections.Generic;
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

    /// <summary>The property as text, or null when it is missing or is not a JSON string.</summary>
    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
