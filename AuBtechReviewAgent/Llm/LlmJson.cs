using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

#pragma warning disable SKEXP0070
using Microsoft.SemanticKernel.Connectors.MistralAI;

namespace AuBtechReviewAgent;

// Structured model output with validation (AGENTS.md rule 1). The answer is parsed into a typed record and checked by a
// validator in code; if it is malformed or fails the check, the model is asked once more with the exact problem
// ("decision must be Included or Excluded"). This replaces ad-hoc regex rescue of half-broken JSON, which could silently
// turn a garbled answer into "Excluded". A validator is told when it checks the answer to the last try (#942): a problem
// it returns then fails the call, so a check that only asks for a better answer keeps this one. How the problem is sent
// back, as the whole prompt again or as an edit of the rejected answer, is in LlmJson.Retry.cs (#1037).
// Each rejected answer is kept with its problem in the run's answer log (LlmAnswerLog.cs, #627), found through the
// recorder passed in or the run's current one. An answer with no JSON object at all is asked for again without using a
// try (LlmJson.Blank.cs, #1357 and #1358).
//
// Before parsing, the first complete {...} object is taken out of the reply, without code fences or surrounding prose,
// and made parseable without guessing. Real line breaks and tabs inside strings, which JSON does not allow, are written as
// \n and \t, which is what the model meant. A backslash that does not start a JSON escape (a path or regex copied from a
// page) is kept as a literal backslash. A quotation mark inside a string that cannot close it (it is not followed by a
// comma, colon or bracket and then a value or name; seen in a live run where it broke a whole section) is kept as an
// escaped quotation mark. The object ends at its matching brace, so text after it is ignored; when the braces never
// balance (a cut-off answer), the text up to the last "}" is returned so the parser's error stays meaningful. Valid JSON is
// never changed. A half of a surrogate pair with no partner becomes U+FFFD: the reader cannot encode it and threw, which
// ended the whole step instead of sending the answer back. The reader throws InvalidOperationException for an escaped
// half of a pair, so that is caught as a parse problem too.
public static partial class LlmJson
{
    private static readonly JsonSerializerOptions Options = CreateOptions();

    public static MistralAIPromptExecutionSettings JsonMode(double temperature)
    {
        var settings = new MistralAIPromptExecutionSettings { Temperature = temperature };
        settings.ExtensionData ??= new Dictionary<string, object>();
        settings.ExtensionData["response_format"] = new { type = "json_object" };
        return settings;
    }

    public static Task<T> GetAsync<T>(
        IChatCompletionService chat, string prompt, PromptExecutionSettings? settings,
        Func<T, string?> validate, int repairAttempts = 1) where T : class =>
        GetAsync<T>(chat, prompt, settings, (answer, _) => validate(answer), repairAttempts);

    public static async Task<T> GetAsync<T>(
        IChatCompletionService chat, string prompt, PromptExecutionSettings? settings,
        TryValidator<T> validate, int repairAttempts = 1) where T : class
    {
        string currentPrompt = prompt;
        ChatHistory? editHistory = null;
        string? form = null;
        string lastProblem = "";
        bool asEdit = RetryAsEdit;
        int blanks = 0;
        for (int attempt = 0; attempt <= repairAttempts; attempt++)
        {
            ChatMessageContent response;
            using (LlmRetryForm.Begin(form))
                response = editHistory != null
                    ? await chat.GetChatMessageContentAsync(editHistory, settings)
                    : await chat.GetChatMessageContentAsync(currentPrompt, settings);
            string raw = response.ToString();
            if (IsBlank(raw) && blanks < BlankRetries)
            {
                ((chat as RecordingChatCompletionService) ?? LlmRecording.Current)?.Answers.Rejected(LlmStage.Name, raw, BlankProblem);
                LlmRejections.Add(BlankProblem);
                if (++blanks == BlankRetries) { editHistory = null; currentPrompt = prompt; }
                form = BlankForm;
                attempt--;
                continue;
            }
            string extracted = ExtractObject(raw);
            T? value = null;
            try
            {
                value = JsonSerializer.Deserialize<T>(extracted, Options);
                lastProblem = value == null ? "The answer was empty." : "";
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                lastProblem = JsonProblem(ex);
            }
            if (value != null) lastProblem = NullProblem(value) ?? Check(validate, value, attempt == repairAttempts);
            if (value != null && lastProblem.Length == 0) return value;

            ((chat as RecordingChatCompletionService) ?? LlmRecording.Current)?.Answers.Rejected(LlmStage.Name, raw, lastProblem);
            LlmRejections.Add(lastProblem);
            editHistory = asEdit && value != null ? EditHistory(prompt, extracted, lastProblem) : null;
            currentPrompt = ResendPrompt(prompt, lastProblem);
            form = editHistory != null ? EditForm : ResendForm;
        }
        throw new LlmOutputException(lastProblem);
    }

    public static string ExtractObject(string raw)
    {
        string text = WithoutLoneSurrogates(raw ?? "");
        int start = text.IndexOf('{');
        if (start < 0) return text.Trim();

        var result = new System.Text.StringBuilder(text.Length - start + 16);
        int depth = 0;
        bool inString = false, escaped = false;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                if (escaped) { escaped = false; result.Append(c); continue; }
                switch (c)
                {
                    case '\\':
                        if (IsEscape(text, i + 1)) { escaped = true; result.Append(c); }
                        else result.Append("\\\\");
                        break;
                    case '"':
                        if (ClosesString(text, i + 1)) { inString = false; result.Append(c); }
                        else result.Append("\\\"");
                        break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        if (c < ' ') result.Append("\\u").Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                        else result.Append(c);
                        break;
                }
                continue;
            }
            result.Append(c);
            if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return result.ToString();
        }

        string escapedText = result.ToString();
        int end = escapedText.LastIndexOf('}');
        return end > 0 ? escapedText.Substring(0, end + 1) : escapedText;
    }

    private static string WithoutLoneSurrogates(string text)
    {
        System.Text.StringBuilder? fixedText = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                fixedText?.Append(c).Append(text[i + 1]);
                i++;
                continue;
            }
            if (!char.IsSurrogate(c))
            {
                fixedText?.Append(c);
                continue;
            }
            fixedText ??= new System.Text.StringBuilder(text.Length).Append(text, 0, i);
            fixedText.Append('\uFFFD');
        }
        return fixedText?.ToString() ?? text;
    }

    private static bool ClosesString(string text, int at)
    {
        int i = SkipSpace(text, at);
        if (i >= text.Length) return true;
        char c = text[i];
        if (c is '}' or ']') return true;
        if (c is not (',' or ':')) return false;
        i = SkipSpace(text, i + 1);
        if (i >= text.Length) return true;
        char next = text[i];
        if (next is '"' or '{' or '[' or '-' || char.IsAsciiDigit(next)) return true;
        return StartsWord(text, i, "true") || StartsWord(text, i, "false") || StartsWord(text, i, "null");
    }

    private static int SkipSpace(string text, int at)
    {
        while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
        return at;
    }

    private static bool StartsWord(string text, int at, string word) =>
        string.CompareOrdinal(text, at, word, 0, word.Length) == 0 &&
        (at + word.Length >= text.Length || !char.IsLetterOrDigit(text[at + word.Length]));

    private static bool IsEscape(string text, int at)
    {
        if (at >= text.Length) return false;
        char c = text[at];
        if (c is '"' or '\\' or '/' or 'b' or 'f' or 'n' or 'r' or 't') return true;
        if (c != 'u' || at + 4 >= text.Length) return false;
        for (int k = 1; k <= 4; k++) if (!Uri.IsHexDigit(text[at + k])) return false;
        return true;
    }

    public static bool OneOf(string? value, params string[] allowed) =>
        value != null && Array.Exists(allowed, a => a.Equals(value, StringComparison.OrdinalIgnoreCase));
}

public delegate string? TryValidator<in T>(T answer, bool lastTry = false);

public class LlmOutputException : Exception
{
    public LlmOutputException(string problem) : base($"The model's answer failed validation: {problem}") { }
}
