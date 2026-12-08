using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The language edit (once called the stylistic pass): the model rewrites a written part into plain technical English
// based on ASD-STE100, at about 80 per cent (issue #599), and code keeps the rewrite only when it changes what the text
// says in no way: it is not far longer or shorter, and it adds or drops no number in digits, no inline [n] citation, no
// quotation and no technical name (a word with two capitals, PRISMA, LangChain, or with a letter and a digit, GPT-4,
// Llama3). A refused rewrite keeps the original, and the ledger records why, so it shows the edit was tried. A rewrite
// with a sentence over PlainEnglish.MaxSentenceWords words is sent back once, with the model's own long sentences; if
// it still has one, the text before the edit is kept. Every ledger entry records PromptVersion, which is raised
// whenever the prompt changes; a test pins it to a fingerprint of the prompt's fixed text and its retry block.
//
// The edit may not bring in the first person (issue #676: "We removed 0 duplicates" in an abstract whose author is
// software). A sentence that says "we", "our" or "us" (lower case only, so "US" the country is not one) where the text
// before the edit did not is put back as it was; when that cannot be done sentence by sentence, because the edit split
// or joined sentences or paragraphs, the whole text before the edit is kept. A rewrite that separates a count in words
// ("three patterns") from the items it counts, where the text before kept them together, is refused (issue #949,
// AnnouncedCount). A rewrite that leaves part of a cited sentence without its citation is refused too (issue #961): in
// a text with citations, the edit may not have more uncited sentences than the text before. The rationale keeps only
// its cited sentences, so the uncited parts were left out and it opened on "They solve this problem"; a text without
// citations (the abstract, the objectives) is never refused for this. An edit may not make a claim stronger either
// (issue #1180): in the Kozak rerun 460d00ba "a tension between a reported willingness to pay" became "Farmers show a
// willingness ... They report a willingness to pay", and a finding from 14 growers read as true of all farmers. A rewrite
// with fewer hedge or contrast words (may, some, suggest, reported, tension, partly ...) than the text before, or with
// more words that widen a claim (all, every, always, generally ...), is refused. The statement on AI use names the edit. Several
// checks are public for unit tests.
public static class LanguageEditor
{
    public const string PromptVersion = "language-edit-v6";

    private static readonly Lazy<string> Template = new(() => PromptTemplate.Hash(
        Prompt(PromptTemplate.Slot("text")) + "\n" + RetryBlock(new[] { (PromptTemplate.Slot("sentence"), 0) })));

    public static string TemplateSha256 => Template.Value;

    private static string Prompt(string rawText) => $$"""
        You are a rigorous academic copyeditor doing a language edit of a draft manuscript. Edit it into plain technical English, based on ASD-STE100 Simplified Technical English, that still reads as natural, good academic English.

        PLAIN TECHNICAL ENGLISH RULES:
        1. Sentence length: keep a descriptive sentence to 25 words or fewer where you can. A sentence of more than 30 words is a fault: split it into shorter sentences. Never split a sentence that announces a count, such as "three patterns: A, B and C", from the items it counts: keep the count and its items in one sentence, and shorten the items instead. When you split a sentence that has a citation marker, end every new sentence with that marker, because code leaves out a sentence without one.
        2. Paragraphs: one topic per paragraph, and at most 6 sentences in a paragraph.
        3. Voice: use the active voice when the text names who acts ("two studies report", "the model screened the records"). Never use the first person ("we", "our", "us"): the author of this text is software, not a person. Where the actor would be "we", keep the conventional passive of a methods description ("records were screened").
        4. Tenses: use simple tenses (the simple present and the simple past).
        5. Verbs, not nominalisations: write "the records were screened", not "screening of the records was performed".
        6. Noun clusters: put at most 3 words in a row that modify one another ("defect prediction model" is the longest allowed). Break a longer cluster up with a preposition ("the accuracy of the defect prediction model").
        7. Complete sentences: never leave out articles ("a", "the"), verbs or other words to make a sentence shorter.
        8. One term per concept: use the same key term for the same concept every time; do not vary it for style.
        9. No filler and no marketing words: delete words and phrases such as "crucially", "importantly", "it is worth noting that", "pivotal", "landscape", "robust", "novel", "cutting-edge", "delve" and "testament", and structures such as "not only ..., but also ...".

        WHAT STAYS FREE:
        Normal academic vocabulary is fine; there is no list of approved words. Vary the rhythm of the sentences and use normal connectives ("however", "because", "in contrast") so the text flows. Use a semicolon only sparingly.

        NEVER CHANGE:
        Citation markers such as [3] or [1, 2] and the claims they support, numbers written as digits, text in quotation marks, the names of tools, models, methods, standards and organisations, and the meaning of any sentence. Do not add content and do not remove content.

        ORIGINAL DRAFT:
        {{rawText}}

        TASK: Edit the draft above into clear, direct academic prose in plain technical English. Retain all factual source references, citations, and specific data points exactly.

        Respond ONLY with the clean, refined academic text paragraph. Do not add introductions, conversational remarks, or markdown code blocks.
        """;

    private static string RetryBlock(IEnumerable<(string Sentence, int Words)> longSentences) =>
        $"\nYOUR FIRST EDIT HAD SENTENCES OF MORE THAN {PlainEnglish.MaxSentenceWords} WORDS. Edit the draft again, and split each of these into shorter sentences, keeping every citation marker with the claim it supports and every count with the items it counts:\n" +
        string.Join("\n", longSentences.Select(l => $"- \"{l.Sentence}\" ({l.Words} words)"));

    public static async Task<(string RefinedText, StyleDeltaLog Delta)> RefineAcademicProseAsync(
        IChatCompletionService chatService,
        string fieldName,
        string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return (string.Empty, new StyleDeltaLog(fieldName, string.Empty, string.Empty));

        StyleDeltaLog Log(string kept, string refined, bool applied = true, string note = "") =>
            new(fieldName, rawText, refined, applied, note, PromptVersion, PlainEnglish.Measure(rawText), PlainEnglish.Measure(kept), FlagsFor(kept));

        string refinedText;
        try
        {
            refinedText = await AskAsync(chatService, Prompt(rawText));
        }
        catch (Exception ex)
        {
            return (rawText, Log(rawText, rawText, false, $"Language edit call failed: {ex.GetType().Name}"));
        }

        if (CheckRewrite(rawText, refinedText) is { } rejection) return (rawText, Log(rawText, refinedText, false, rejection));
        if (WithoutAddedFirstPerson(rawText, refinedText, out string? voice) is not { } thirdPerson)
            return (rawText, Log(rawText, refinedText, false, voice!));
        refinedText = thirdPerson;

        var tooLong = PlainEnglish.LongSentences(refinedText);
        if (tooLong.Count == 0) return (refinedText, Log(refinedText, refinedText, note: voice ?? ""));

        string first = $"The first edit had {Sentences(tooLong.Count)} over {PlainEnglish.MaxSentenceWords} words ({string.Join(", ", tooLong.Select(l => l.Words))}); it was sent back once.";
        string retried;
        try
        {
            retried = await AskAsync(chatService, Prompt(rawText) + RetryBlock(tooLong));
        }
        catch (Exception ex)
        {
            return (rawText, Log(rawText, refinedText, false, $"{first} The second call failed ({ex.GetType().Name}); the text before the edit was kept."));
        }
        if (CheckRewrite(rawText, retried) is { } again)
            return (rawText, Log(rawText, retried, false, $"{first} {again} The text before the edit was kept."));
        if (WithoutAddedFirstPerson(rawText, retried, out string? retriedVoice) is not { } retriedThird)
            return (rawText, Log(rawText, retried, false, $"{first} {retriedVoice}"));
        retried = retriedThird;
        var stillLong = PlainEnglish.LongSentences(retried);
        if (stillLong.Count > 0)
            return (rawText, Log(rawText, retried, false,
                $"{first} The second edit still had {Sentences(stillLong.Count)} over {PlainEnglish.MaxSentenceWords} words ({string.Join(", ", stillLong.Select(l => l.Words))}); the text before the edit was kept."));
        return (retried, Log(retried, retried, true, $"{first} The second edit split them." + (retriedVoice == null ? "" : " " + retriedVoice)));
    }

    private static readonly Regex FirstPerson = new(@"\b(?:[Ww]e|[Oo]urs?|[Oo]urselves|us)\b", RegexOptions.Compiled);

    public static string? WithoutAddedFirstPerson(string original, string edit, out string? note)
    {
        note = null;
        int Count(string text) => FirstPerson.Matches(text).Count;
        if (Count(edit) <= Count(original)) return edit;
        var before = PlainEnglish.Paragraphs(original).Select(PlainEnglish.Sentences).ToList();
        var after = PlainEnglish.Paragraphs(edit).Select(PlainEnglish.Sentences).ToList();
        if (before.Count != after.Count || before.Where((p, i) => p.Count != after[i].Count).Any())
        {
            note = "The edit brought in the first person (\"we\", \"our\" or \"us\"), which a text written by software does not use, and its sentences do not match the text before the edit one to one; the text before the edit was kept.";
            return null;
        }
        var restored = new List<string>();
        var paragraphs = after.Select((p, i) => string.Join(" ", p.Select((s, j) =>
        {
            if (!FirstPerson.IsMatch(s) || Count(s) <= Count(before[i][j])) return s;
            restored.Add(s);
            return before[i][j];
        }))).ToList();
        string merged = string.Join("\n\n", paragraphs);
        if (CheckRewrite(original, merged) is { } problem)
        {
            note = $"The edit brought in the first person, and putting the sentences back as they were failed the checks ({problem}); the text before the edit was kept.";
            return null;
        }
        note = $"The edit brought in the first person, which a text written by software does not use; {(restored.Count == 1 ? "1 sentence was" : $"{restored.Count} sentences were")} put back as before the edit: " +
               string.Join(" ", restored.Select(r => $"\"{r}\""));
        return merged;
    }

    private static async Task<string> AskAsync(IChatCompletionService chat, string prompt) =>
        (await chat.GetChatMessageContentAsync(prompt)).ToString().Trim();

    private static string Sentences(int n) => n == 1 ? "1 sentence" : $"{n} sentences";

    private static List<string> FlagsFor(string kept) =>
        PlainEnglish.Flags(kept).Concat(PlainEnglish.LongSentences(kept)
            .Select(l => $"Sentence of {l.Words} words (more than {PlainEnglish.MaxSentenceWords}), as before the edit: \"{l.Sentence}\"")).ToList();

    public static string? UncitedSplitProblem(string original, string rewrite)
    {
        if (!Citation.IsMatch(original)) return null;
        static List<string> Uncited(string text) => CitationSupportChecker.SplitSentences(text).Select(s => s.Trim()).Where(s => !Citation.IsMatch(s)).ToList();
        var before = Uncited(original);
        var after = Uncited(rewrite);
        if (after.Count <= before.Count) return null;
        string first = after.FirstOrDefault(s => !before.Contains(s, StringComparer.Ordinal)) ?? after[0];
        return $"Rewrite left part of a cited sentence without its citation: \"{first}\" has none, where the text before the edit had {(before.Count == 1 ? "1 uncited sentence" : $"{before.Count} uncited sentences")}.";
    }

    private static readonly Regex Citation = new(@"\[\d+(?:\s*[,–-]\s*\d+)*\]", RegexOptions.Compiled);
    private static readonly Regex Quotation = new(@"""([^""]{3,})""|“([^”]{3,})”", RegexOptions.Compiled);

    private static readonly Regex TechnicalName = new(@"\b(?=[\w-]*\p{Lu}[\w-]*\p{Lu}|[\w-]*\p{L}[\w-]*\d|[\w-]*\d[\w-]*\p{L})[\p{L}\p{N}][\w-]*", RegexOptions.Compiled);

    private static readonly Regex HedgeWord = new(
        @"\b(?:may|might|could|some|several|few|suggest\w*|indicat\w*|appear\w*|seem\w*|possibl\w*|likely|unlikely|perhaps|partly|partial(?:ly)?|tension|report\w*|limited|preliminary|potential(?:ly)?|tentative(?:ly)?|but|however|although|whereas|while)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex WideningWord = new(@"\b(?:all|every|always|generally|universally|invariably|consistently|clearly|proves?|proven)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string? StrongerClaimProblem(string original, string rewrite)
    {
        int hedgesBefore = HedgeWord.Matches(original).Count, hedgesAfter = HedgeWord.Matches(rewrite).Count;
        if (hedgesAfter < hedgesBefore)
            return $"Rewrite dropped a hedge or contrast word ({hedgesBefore} before, {hedgesAfter} after), so a claim reads as stronger or wider than the text before.";
        int widerBefore = WideningWord.Matches(original).Count, widerAfter = WideningWord.Matches(rewrite).Count;
        return widerAfter > widerBefore
            ? $"Rewrite added a word that widens a claim ({string.Join(", ", WideningWord.Matches(rewrite).Select(m => m.Value.ToLowerInvariant()).Distinct())}), so a claim reads as wider than the text before."
            : null;
    }

    public static string? CheckRewrite(string original, string rewrite)
    {
        if (string.IsNullOrWhiteSpace(rewrite)) return "Rewrite was empty.";

        double ratio = rewrite.Length / (double)Math.Max(1, original.Length);
        if (ratio > 1.6) return $"Rewrite is {ratio:0.0}x the original length; a copy-edit should not add content.";
        if (ratio < 0.4) return $"Rewrite is {ratio:0.0}x the original length; a copy-edit should not remove content.";

        var citesBefore = Citation.Matches(original).Select(m => m.Value).OrderBy(x => x).ToList();
        var citesAfter = Citation.Matches(rewrite).Select(m => m.Value).OrderBy(x => x).ToList();
        if (!citesBefore.SequenceEqual(citesAfter)) return "Rewrite changed the inline [n] citations.";

        var numsBefore = Regex.Matches(Regex.Replace(original, @"\[[^\]]*\]", ""), @"\d+(?:[.,]\d+)?").Select(m => m.Value).OrderBy(x => x).ToList();
        var numsAfter = Regex.Matches(Regex.Replace(rewrite, @"\[[^\]]*\]", ""), @"\d+(?:[.,]\d+)?").Select(m => m.Value).OrderBy(x => x).ToList();
        if (!numsBefore.SequenceEqual(numsAfter)) return "Rewrite added, removed or changed a number.";

        string plainRewrite = rewrite.Replace('“', '"').Replace('”', '"');
        foreach (Match q in Quotation.Matches(original))
        {
            string quoted = q.Groups[1].Success ? q.Groups[1].Value : q.Groups[2].Value;
            if (!plainRewrite.Contains(quoted, StringComparison.Ordinal)) return "Rewrite changed a quotation.";
        }

        if (AnnouncedCount.SplitListProblem(original, rewrite) is { } list) return list;
        if (UncitedSplitProblem(original, rewrite) is { } uncited) return uncited;

        if (StrongerClaimProblem(original, rewrite) is { } stronger) return stronger;

        var namesAfter = TechnicalName.Matches(rewrite).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        var lost = TechnicalName.Matches(original).Select(m => m.Value).Where(n => !namesAfter.Contains(n)).Distinct().ToList();
        if (lost.Count > 0) return $"Rewrite dropped or changed a technical name: {string.Join(", ", lost)}.";

        return null;
    }
}
