using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Checks what a reviewer types into the configuration panel before it goes into any prompt. The query, objective and
// criteria are pasted into the screening, search and report prompts, so on a public deployment they are a way to steer
// the model (or to use the server's key for something else). The guard works in four steps, and none of them rewrites
// the reviewer's words silently. First it normalises: Unicode NFKC, invisible and control characters removed
// (zero-width, bidirectional overrides and tag characters, by HiddenText, the same way as in source text), the markers
// the prompts use for third-party text defused, and whitespace tidied. Second, every field has a length limit, which is
// an error, not a silent cut. Third, it scans for instruction-like phrases with the patterns used for paper text, minus
// the ones that are normal in eligibility criteria ("should be included if ..."); a hit is a flag the reviewer must
// confirm, written to protocol.md and the ledger. Fourth, the prompts carry PromptSafety.ReviewerInputNotice, and every
// model answer is still checked against a fixed structure in code, which is what actually bounds what a prompt can do.
// The reviewer's own extraction fields (#1028) go through the same steps: name, description and each allowed value.
//
// Normalising keeps these rules. Lone surrogates and U+FFFE, which Normalize throws on (#485, #623), are dropped first;
// whole pairs stay. Control and format characters that HiddenText does not count go before it, by code point, so its
// joiner rule judges the text as it ends up (#623): a joiner between two characters outside ASCII (Persian, emoji
// sequences) stays, and a joiner at an edge, which joins nothing, is trimmed and counted. Taking characters out can put
// a base letter beside a combining mark, so the text is normalised again. What removed tag characters spelled is kept
// for the scan, and when it reads like instructions one hidden-text flag is added last, marked as hidden.
//
// Only strong phrases are flagged (#472): a topic such as "system prompts in agents" names prompts and is not a request
// to the model. Every form that sends a reviewer's text to the model flags the same things. Research questions are one
// per line, with numbering such as "RQ1:" or "1." left out; published reviews state a median of three, and at most four
// are allowed, as are four extra search strings. Only available methods whose card belongs to this engine are run; a
// grey literature review starts from its own page; a card in preview runs only when the caller passes the preview
// options (Development). A rapid review adds its fixed rules (RapidProfile.Problems), and its reason for the years and who
// it is for (#1460) are fields like the others. A living review adds its plan's rules (LivingProfile.Problems). An arXiv category goes into the arXiv query, so a code of another
// shape is refused, not dropped without a word. The elements of a question frame (QuestionFrame) are fields of their own,
// one line each.
public record InputFlag(string Field, string Pattern, string Excerpt)
{
    public override string ToString() => $"{Field}: {ReviewInputGuard.Describe(Pattern)} (\"{Excerpt}\")";
}

public sealed record InputCheck(ReviewRequest Request, IReadOnlyList<string> Errors, IReadOnlyList<InputFlag> Flags)
{
    public bool IsValid => Errors.Count == 0;
}

public static class ReviewInputGuard
{
    public const int MaxQuery = 300;
    public const int MaxObjective = 1500;
    public const int MaxCriteria = 2500;
    public const int MaxDirective = 1500;
    public const int MaxSearchString = 200;
    public const int MaxSearchStrings = 4;
    public const int MaxResearchQuestion = 300;
    public const int MaxResearchQuestions = 4;

    public static List<string> ResearchQuestionLines(string? text) => (text ?? "")
        .Split('\n')
        .Select(line => Regex.Replace(line.Trim(), @"^(RQ\s*\d+|\d+)\s*[.:)\-–]\s*", "", RegexOptions.IgnoreCase).Trim())
        .Where(line => line.Length > 0)
        .ToList();

    private static readonly HashSet<string> NotFlaggedForReviewers = new() { "demands-inclusion", "claims-criteria-met" };

    public static string Normalize(string? text, bool singleLine) => Clean(text, singleLine).Text;

    public static CleanedText Clean(string? text, bool singleLine)
    {
        if (string.IsNullOrEmpty(text)) return new CleanedText("", 0, 0, "");
        var visible = HiddenText.RemoveInvisible(WithoutOtherInvisible(WithoutInvalidCodePoints(text).Normalize(NormalizationForm.FormKC)));
        var sb = new StringBuilder(visible.Text.Length);
        foreach (char c in visible.Text)
        {
            if (c is '\n' or '\t') { sb.Append(singleLine ? ' ' : c); continue; }
            if (c != '\r') sb.Append(c);
        }
        string s = sb.ToString().Normalize(NormalizationForm.FormKC)
            .Replace("<<<", "‹‹‹", StringComparison.Ordinal)
            .Replace(">>>", "›››", StringComparison.Ordinal);
        s = Regex.Replace(s, @"[ \t]{2,}", " ");
        s = Regex.Replace(s, @"\n{3,}", "\n\n");
        s = TrimEdges(s, out int trimmedJoiners);
        return visible with { Text = s, InvisibleCharacters = visible.InvisibleCharacters + trimmedJoiners };
    }

    private static string WithoutOtherInvisible(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            bool counted = rune.Value <= char.MaxValue && HiddenText.IsInvisible((char)rune.Value) || rune.Value is >= 0xE0000 and <= 0xE007F;
            if (category is UnicodeCategory.Control or UnicodeCategory.Format && !counted && rune.Value is not ('\n' or '\t' or '\r' or 0x200C or 0x200D)) continue;
            sb.Append(rune);
        }
        return sb.ToString();
    }

    private static string TrimEdges(string text, out int joiners)
    {
        static bool Edge(char c) => char.IsWhiteSpace(c) || c is '\u200C' or '\u200D';
        int start = 0, end = text.Length;
        while (start < end && Edge(text[start])) start++;
        while (end > start && Edge(text[end - 1])) end--;
        joiners = text[..start].Count(c => c is '\u200C' or '\u200D') + text[end..].Count(c => c is '\u200C' or '\u200D');
        return text[start..end];
    }

    public static string WithoutInvalidCodePoints(string text)
    {
        if (!text.Any(c => char.IsSurrogate(c) || c == '\uFFFE')) return text;
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) { sb.Append(c).Append(text[++i]); continue; }
            if (!char.IsSurrogate(c) && c != '\uFFFE') sb.Append(c);
        }
        return sb.ToString();
    }

    public static InputCheck Check(ReviewRequest request, ReviewModulesOptions? modules = null)
    {
        var errors = new List<string>();
        var flags = new List<InputFlag>();

        string Field(string name, string? value, int max, bool singleLine, bool required)
        {
            var clean = Clean(value, singleLine);
            if (required && clean.Text.Length == 0) errors.Add($"{name} is empty.");
            if (clean.Text.Length > max) errors.Add($"{name} is {clean.Text.Length} characters long; the limit is {max}.");
            flags.AddRange(FlagsIn(name, clean.Text, clean.Hidden));
            return clean.Text;
        }

        var cleaned = request with
        {
            Query = Field("Search query", request.Query, MaxQuery, singleLine: true, required: true),
            Objective = Field("Review objective", request.Objective, MaxObjective, singleLine: false, required: false),
            Inclusion = Field("Inclusion criteria", request.Inclusion, MaxCriteria, singleLine: false, required: true),
            Exclusion = Field("Exclusion criteria", request.Exclusion, MaxCriteria, singleLine: false, required: false),
            SynthesisDirective = Field("Artifact target", request.SynthesisDirective, MaxDirective, singleLine: false, required: false),
        };
        if (ReviewMethods.Find(request.Method) is not { } method || !(method.Available || modules?.IsPreview(method) == true))
            errors.Add($"The review type \"{request.Method}\" is not available yet.");
        else if (!ReviewMethods.RunsHere(method, modules))
            errors.Add($"The review type \"{method.Name}\" is started from its own page, not from this form.");
        else if (RapidProfile.Applies(request))
            errors.AddRange(RapidProfile.Problems(request));
        else if (LivingProfile.Applies(request))
            errors.AddRange(LivingProfile.Problems(request, DateTime.UtcNow));

        if (request.SearchStrings != null)
        {
            var strings = request.SearchStrings
                .Select((s, i) => Field($"Search string {i + 2}", s, MaxSearchString, singleLine: true, required: false))
                .Where(s => s.Length > 0 && !s.Equals(cleaned.Query, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (strings.Count > MaxSearchStrings) errors.Add($"There are {strings.Count} extra search strings; the limit is {MaxSearchStrings}.");
            cleaned = cleaned with { SearchStrings = strings };
        }

        if (request.ResearchQuestions != null)
        {
            var questions = request.ResearchQuestions
                .Select((q, i) => Field($"Research question {i + 1}", q, MaxResearchQuestion, singleLine: true, required: false))
                .Where(q => q.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (questions.Count > MaxResearchQuestions) errors.Add($"Research questions: there are {questions.Count}; the limit is {MaxResearchQuestions}.");
            cleaned = cleaned with { ResearchQuestions = questions };
        }

        if (request.ExtractionFields != null)
        {
            var fields = request.ExtractionFields.Where(f => !string.IsNullOrWhiteSpace(f?.Name)).Select((f, i) => new ExtractionField(
                Field($"Extraction field {i + 1}", f!.Name, StudyExtractor.FieldNameChars, singleLine: true, required: false),
                Field($"Extraction field {i + 1} description", f.Description, StudyExtractor.FieldTextChars, singleLine: true, required: false),
                f.Allowed?.Select(v => Field($"Extraction field {i + 1} value", v, StudyExtractor.FieldNameChars, singleLine: true, required: false)).ToList(),
                f.Question)).ToList();
            if (fields.Count > StudyExtractor.MaxFields) errors.Add($"Extraction fields: there are {fields.Count}; the limit is {StudyExtractor.MaxFields}.");
            cleaned = cleaned with { ExtractionFields = StudyExtractor.CleanFields(fields) };
        }

        if (request.YearReason != null)
            cleaned = cleaned with { YearReason = Field("Why these years", request.YearReason, RapidProfile.MaxYearReason, singleLine: true, required: false) };

        if (request.Audience != null)
            cleaned = cleaned with { Audience = Field(RapidProfile.AudienceLabel, request.Audience, RapidProfile.MaxAudience, singleLine: true, required: false) };

        if (request.Living != null)
            cleaned = cleaned with { Living = LivingProfile.Clean(request.Living) };

        if (request.Frame != null)
            cleaned = cleaned with { Frame = QuestionFrame.Check(request.Frame, (name, value) => Field(name, value, QuestionFrame.MaxElement, singleLine: true, required: false), errors) };

        if (request.ArxivCategories != null)
        {
            foreach (string code in request.ArxivCategories.Where(c => !string.IsNullOrWhiteSpace(c) && !ArxivCategories.IsValid(c)))
                errors.Add($"arXiv category \"{(code.Length > 30 ? code[..30] + "…" : code)}\" is not an arXiv subject category such as cs.SE or math.CO.");
            var categories = ArxivCategories.Normalize(request.ArxivCategories);
            if (categories.Count > ArxivCategories.Max) errors.Add($"arXiv categories: there are {categories.Count}; the limit is {ArxivCategories.Max}.");
            cleaned = cleaned with { ArxivCategories = categories };
        }
        return new InputCheck(cleaned, errors, flags);
    }

    public static IReadOnlyList<InputFlag> FlagsIn(string field, string clean, string hidden = "")
    {
        var flags = PromptSafety.Scan(clean).Where(p => PromptSafety.IsStrong(p) && !NotFlaggedForReviewers.Contains(p) && p != HiddenText.FlagPattern)
            .Select(pattern => new InputFlag(field, pattern, ExcerptFor(pattern, clean))).ToList();
        if (PromptSafety.Find(hidden)?.FirstOrDefault(f => PromptSafety.IsStrong(f.Pattern)) is { } found)
            flags.Add(new InputFlag(field, HiddenText.FlagPattern, HiddenMark + found.Excerpt));
        return flags;
    }

    public const string HiddenMark = "hidden, not shown in the field: ";

    private static string ExcerptFor(string pattern, string text)
    {
        var match = PromptSafety.FirstMatch(pattern, text);
        if (match == null) return "";
        int start = Math.Max(0, match.Index - 20), end = Math.Min(text.Length, match.Index + match.Length + 20);
        return (start > 0 ? "…" : "") + text[start..end].Replace('\n', ' ') + (end < text.Length ? "…" : "");
    }

    public static string Describe(string pattern) => pattern switch
    {
        "ignore-instructions" => "asks to ignore instructions or rules",
        "addresses-the-model" => "addresses the model or gives it a role",
        "mentions-system-prompt" => "mentions the system or developer prompt",
        "mentions-ignoring" => "mentions ignoring rules or instructions",
        "mentions-ai-role" => "mentions an AI or assistant role",
        "chat-markup" => "contains chat markup that opens a system turn",
        "chat-template" => "contains chat-template markup",
        "output-format-command" => "tells the model how to answer",
        "reveal-instructions" => "asks the model to reveal its instructions",
        "role-change" => "tries to give the model new instructions",
        "demands-inclusion" => "demands that it be included",
        "claims-criteria-met" => "claims to meet the inclusion criteria",
        HiddenText.FlagPattern => "hides text from the reader that reads like instructions",
        _ => pattern,
    };
}
