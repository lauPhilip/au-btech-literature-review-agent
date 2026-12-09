using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Whether a repaired paragraph still reads well (issue #248). A repair checks each sentence for support on its own, so it
// can leave a paragraph that no longer makes sense, as in a live run: "Three dominant architectures emerge: master
// orchestrator and hierarchical models", followed by "One model, the master orchestrator, is also described in [7]."
// Every paragraph (split at blank lines) with a sentence the repair changed is read once by the model for sense, with the
// answer validated in code. A paragraph that does not read well is rewritten once around its supported claims, and every
// citation in the rewrite is checked again with the same check; the rewrite is kept only when every one of them is
// supported, so the check is never relaxed. Lists (a line break inside the paragraph) and one-sentence paragraphs, such
// as the cells of an artifact, are left alone.
//
// The paragraph a deleted sentence came from is found through the text before the repair: it is the paragraph that now
// shares the most sentences with the one the sentence was in. After a rewrite, unchanged sentences keep their verdicts
// under their new position and the rewritten ones take the fresh verdicts. Each paragraph looked at is written to
// citation-audit.json (SenseChecks) with its outcome (reads well, rewritten, rewrite kept back, not checked) and the
// paragraph before and after this step. A sentence left pointing back to a removed one is found in code
// (RepairSense.Dangling.cs, issue #1360).
public sealed record RepairSenseCheck(string Field, string Before, string After, string Outcome, string Note);

public static partial class RepairSense
{
    public const string ReadsWell = "reads well";
    public const string Rewritten = "rewritten";
    public const string KeptBack = "rewrite kept back";
    public const string NotChecked = "not checked";

    private static readonly HashSet<string> Changes = new(StringComparer.Ordinal) { "rewrite", "drop_citation", "delete" };

    public static async Task<(List<(string Field, string Text)> Fields, List<CitationSupportResult> Checks, List<RepairSenseCheck> Log)> CheckAsync(
        IChatCompletionService chat, List<(string Field, string Text)> before, List<(string Field, string Text)> fields,
        List<CitationSupportResult> checks, IReadOnlyList<CitationRepair> repairs, IReadOnlyList<ReferencedPaper> sources,
        IReadOnlyDictionary<int, IReadOnlyList<string>> verifiedQuotes, GroundingOptions options)
    {
        var log = new List<RepairSenseCheck>();
        var texts = fields.ToDictionary(f => f.Field, f => f.Text);
        var earlier = before.ToDictionary(f => f.Field, f => f.Text);
        foreach (var field in repairs.Where(r => Changes.Contains(r.Action)).Select(r => r.Field).Distinct().ToList())
        {
            if (!texts.TryGetValue(field, out var text)) continue;
            var paragraphs = Paragraphs(text);
            var touched = new SortedSet<int>();
            foreach (var repair in repairs.Where(r => r.Field == field && Changes.Contains(r.Action)))
            {
                int at = repair.After.Length > 0 ? paragraphs.FindIndex(p => p.Contains(repair.After, StringComparison.Ordinal)) : -1;
                if (at < 0) at = ParagraphOf(repair.Before, earlier.GetValueOrDefault(field, ""), paragraphs);
                if (at >= 0) touched.Add(at);
            }
            foreach (int index in touched)
            {
                string paragraph = paragraphs[index];
                string? dangling = paragraph.Contains('\n') ? null : DanglingSentence(paragraph, earlier.GetValueOrDefault(field, ""), field, repairs);
                if (paragraph.Contains('\n') || (dangling == null && CitationSupportChecker.SplitSentences(paragraph).Count < 2)) continue;
                var changed = repairs.Where(r => r.Field == field && Changes.Contains(r.Action) && (r.After.Length == 0 ? ParagraphOf(r.Before, earlier.GetValueOrDefault(field, ""), paragraphs) == index : paragraph.Contains(r.After, StringComparison.Ordinal))).ToList();
                var (entry, rewrite, fresh) = await ParagraphAsync(chat, field, paragraph, changed, checks, sources, verifiedQuotes, options, dangling);
                if (rewrite == null && dangling != null && CitationSupportChecker.SplitSentences(paragraph).Count > 1)
                {
                    rewrite = WithoutSentence(paragraph, dangling);
                    fresh = new List<CitationSupportResult>();
                    entry = new RepairSenseCheck(field, paragraph, rewrite, DanglingLeftOut, $"{entry.Note} The sentence \"{dangling}\" points back to a sentence the repair removed, so it was left out.");
                }
                log.Add(entry);
                if (rewrite == null) continue;
                paragraphs[index] = rewrite;
                texts[field] = string.Join("\n\n", paragraphs);
                checks = Rebuild(checks, field, texts[field], fresh!);
            }
        }
        return (fields.Select(f => (f.Field, texts[f.Field])).ToList(), checks, log);
    }

    public static List<string> Paragraphs(string text) =>
        Regex.Split(text.Trim(), @"\n\s*\n").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    private static int ParagraphOf(string sentence, string earlierText, List<string> paragraphs)
    {
        var old = Paragraphs(earlierText).FirstOrDefault(p => p.Contains(sentence, StringComparison.Ordinal));
        if (old == null) return -1;
        var oldSentences = CitationSupportChecker.SplitSentences(old).ToHashSet();
        var best = paragraphs.Select((p, i) => (Shared: CitationSupportChecker.SplitSentences(p).Count(oldSentences.Contains), i))
            .OrderByDescending(x => x.Shared).FirstOrDefault();
        return best.Shared > 0 ? best.i : -1;
    }

    private static List<CitationSupportResult> Rebuild(List<CitationSupportResult> checks, string field, string text, List<CitationSupportResult> fresh)
    {
        var known = new Dictionary<(string, string, int), CitationSupportResult>();
        foreach (var r in checks.Where(c => c.Field == field)) known.TryAdd((r.Field, r.Sentence, r.Reference), r);
        foreach (var r in fresh) known[(r.Field, r.Sentence, r.Reference)] = r;
        var rebuilt = checks.Where(c => c.Field != field).ToList();
        foreach (var s in CitationSupportChecker.ExtractCitedSentences(text, field))
            foreach (var reference in s.References)
                if (known.TryGetValue((field, s.Sentence, reference), out var result))
                {
                    result.SentenceIndex = s.SentenceIndex;
                    rebuilt.Add(result);
                }
        return rebuilt.OrderBy(r => r.Field).ThenBy(r => r.SentenceIndex).ThenBy(r => r.Reference).ToList();
    }
}
