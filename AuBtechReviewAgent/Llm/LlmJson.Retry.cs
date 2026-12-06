using System;
using System.Threading;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// How LlmJson sends a rejected answer back (#1037). The "resend" form, the default, sends the whole prompt again with the
// problem appended, so the model writes its answer again from nothing. The "edit" form (Llm:RetryAsEdit) sends a chat
// history instead: the original prompt as the user turn, the rejected JSON as the model's own turn, and a short user turn
// that names the problem and asks for the same JSON with only that problem fixed. The first two turns match the first
// call, so a provider's prompt cache can serve them, and an edit needs less thinking than a fresh write. The validator
// judges the edited answer exactly as it judges any other. When the last answer could not be read as JSON there is no
// draft to edit, so the resend form is used. The first call is never changed, so pinned prompts and golden files hold.
// RetryAsEditDefault is set once at startup from LlmOptions; RetryAsEditScope overrides it in one async flow (tests, the
// benchmark). LlmRetryForm names the form of the call in flight, so the recorder can write it into llm-calls.json.
public static partial class LlmJson
{
    public const string ResendForm = "resend";
    public const string EditForm = "edit";

    public static bool RetryAsEditDefault { get; set; }

    private static readonly AsyncLocal<bool?> RetryAsEditOverride = new();

    public static bool RetryAsEdit => RetryAsEditOverride.Value ?? RetryAsEditDefault;

    public static IDisposable RetryAsEditScope(bool asEdit)
    {
        bool? previous = RetryAsEditOverride.Value;
        RetryAsEditOverride.Value = asEdit;
        return new RestoreOverride(previous);
    }

    public static string ResendPrompt(string prompt, string problem) =>
        prompt + "\n\nYOUR PREVIOUS ANSWER WAS REJECTED: " + problem +
        "\nAnswer again with only the JSON object in the required structure.";

    public static string EditRequest(string problem) =>
        "YOUR ANSWER ABOVE WAS REJECTED: " + problem +
        "\nReturn the same JSON object with only this problem fixed. Keep everything else exactly as it was." +
        "\nAnswer with only the JSON object in the required structure.";

    public static ChatHistory EditHistory(string prompt, string previousAnswer, string problem)
    {
        var history = new ChatHistory();
        history.AddUserMessage(prompt);
        history.AddAssistantMessage(previousAnswer);
        history.AddUserMessage(EditRequest(problem));
        return history;
    }

    private sealed class RestoreOverride : IDisposable
    {
        private readonly bool? _previous;
        public RestoreOverride(bool? previous) => _previous = previous;
        public void Dispose() => RetryAsEditOverride.Value = _previous;
    }
}

public static class LlmRetryForm
{
    private static readonly AsyncLocal<string?> Current = new();

    public static string? Name => Current.Value;

    public static IDisposable Begin(string? form)
    {
        string? previous = Current.Value;
        Current.Value = form;
        return new Restore(previous);
    }

    private sealed class Restore : IDisposable
    {
        private readonly string? _previous;
        public Restore(string? previous) => _previous = previous;
        public void Dispose() => Current.Value = _previous;
    }
}
