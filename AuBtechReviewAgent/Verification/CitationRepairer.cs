using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The citation repair, shared by every kind of review. For each section, one call asks the model to rewrite each sentence
// whose citation the support check rejected from the cited source's evidence, to drop that citation, or to delete the
// sentence, and the answer is validated in code. A rewrite may only keep or remove the sentence's own citations, never add
// one, and a rewrite that gives back the same sentence changed nothing, so it is not recorded as one (issue #569). Only
// the changed sentences are checked again, with the review's own wording and cache as in the first check; unchanged
// sentences keep their verdicts under their new position. A rewrite narrows the claim of the flagged citations but keeps
// the sentence's other citations; when one of those is then judged worse than before, the rewrite is undone and the
// sentence keeps its first verdicts (issue #124). Every decision goes into the repair log in citation-audit.json (one
// CitationRepair per sentence, Pass 1 or 2), so nothing is changed silently.
//
// The repair looks at citations that are not supported or partly supported (the sentence claims more than the paper
// says), and at positive verdicts whose quote was not found. Not at "insufficient evidence": with only an abstract there
// is nothing to rewrite the sentence from. A dropped citation takes the clause it alone backed with it (#1194,
// CitationRepairer.Clause.cs). A drop or rewrite that leaves a sentence with no citation is not applied when the sentence
// still reads as a finding (ReviewWriter.UncitedAttribution): in El-Attar run dd375a23 dropping [3] left "because a
// controlled experiment reports generalization limitations" with nothing to point to (#1194). The sentence keeps its
// verdict, so the second pass rewrites it again or removes it. The limitations, future research and conclusion may name
// kinds of study, as in the writing check (issue #561). DefaultReview is how the prompts name the review when no other kind is given.
public record CitationRepair(string Field, string Before, string After, string Action, IReadOnlyList<int> FlaggedReferences, string InitialVerdicts, string Note, int Pass = 1);

public static partial class CitationRepairer
{
    public const string DefaultReview = "systematic literature review";

    private sealed class RepairAnswer { public List<RepairItem>? Repairs { get; set; } }
    private sealed record RepairBatch(string Field, List<(int Id, string Sentence, List<CitationSupportResult> Checks)> Items, List<RepairItem> Answers, string? Error);
    private sealed class RepairItem { public int Id { get; set; } public string Action { get; set; } = ""; public string? Sentence { get; set; } public string? Reason { get; set; } }

    private static bool NamesKindsOfStudy(string field) =>
        SectionRole(field) is { } role && (role.StartsWith("Future research", StringComparison.Ordinal) || role.StartsWith("Limitations", StringComparison.Ordinal) ||
                                           role.StartsWith("Conclusion", StringComparison.Ordinal));

    public static string RemoveReference(string sentence, int reference)
    {
        string cleaned = Regex.Replace(sentence, @"\s*\[(\d+(?:\s*[,–-]\s*\d+)*)\]", m =>
        {
            var refs = CitationSupportChecker.ReferencesIn(m.Value).Where(r => r != reference).ToList();
            if (refs.Count == 0) return "";
            string lead = m.Value.Length > 0 && char.IsWhiteSpace(m.Value[0]) ? " " : "";
            return $"{lead}[{string.Join(", ", refs)}]";
        });
        return Regex.Replace(cleaned, @"\s+([.,;:!?])", "$1");
    }

    public static bool NeedsRepair(CitationSupportResult r) =>
        r.Verdict is CitationSupportChecker.NotSupported or CitationSupportChecker.Partial ||
        (r.Verdict == CitationSupportChecker.Unverifiable && r.EvidenceBasis != "none" && r.Reason.StartsWith("Model said", StringComparison.Ordinal));

    public static async Task<(List<(string Field, string Text)> Fields, List<CitationSupportResult> Results, List<CitationRepair> Repairs)> RepairAsync(
        IChatCompletionService chat, List<(string Field, string Text)> fields, List<CitationSupportResult> results,
        IReadOnlyList<ReferencedPaper> papers, IReadOnlyDictionary<int, IReadOnlyList<string>> findings, int referenceCount,
        int parallelism = 1, bool secondCheck = false, string review = DefaultReview, Func<CitationSupportResult, bool>? needsRepair = null,
        CheckCache? cache = null)
    {
        var repairs = new List<CitationRepair>();
        var flagged = results.Where(needsRepair ?? NeedsRepair).ToList();
        if (flagged.Count == 0) return (fields, results, repairs);

        var byRef = papers.ToDictionary(p => p.ReferenceNumber);
        string Evidence(int reference, string sentence)
        {
            if (!byRef.TryGetValue(reference, out var p)) return "(no text)";
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(p.Abstract)) sb.AppendLine($"Abstract: {p.Abstract.Trim()}");
            if (findings.TryGetValue(reference, out var quotes)) foreach (var q in quotes) sb.AppendLine($"Verified quote: {q}");
            foreach (var c in GroundingContextBuilder.SelectChunks(p.Chunks, TextRelevance.Terms(sentence), 4)) sb.AppendLine($"[page {c.PageNumber}]: {c.Text}");
            return sb.ToString();
        }

        using var throttle = new SemaphoreSlim(Math.Max(1, parallelism));
        var work = flagged.GroupBy(r => r.Field).Select(group => Task.Run(async () =>
        {
            await throttle.WaitAsync();
            try
            {
                var items = group.GroupBy(r => r.SentenceIndex).OrderBy(g => g.Key).Select((g, i) => (Id: i + 1, Sentence: g.First().Sentence, Checks: g.ToList())).ToList();
                var data = new StringBuilder();
                foreach (var item in items)
                {
                    data.AppendLine($"ITEM {item.Id}: {item.Sentence}");
                    foreach (var check in item.Checks)
                    {
                        data.AppendLine($"  Citation [{check.Reference}] was judged {check.Verdict.Replace('_', ' ')}: {check.Reason}");
                        data.AppendLine($"  Part attributed to [{check.Reference}]: \"{check.AttributedText}\"");
                        data.AppendLine($"  Evidence from [{check.Reference}]:\n{Evidence(check.Reference, item.Sentence)}");
                    }
                    data.AppendLine();
                }
                string prompt = $$"""
                    You are correcting citations in a {{review}}. An automated check found that the sentences below attribute more to a cited paper than its text supports (not supported, or only partly supported). For each item, choose one action:
                    - "rewrite": return the sentence with the part attributed to each flagged paper changed so that it says what the evidence below says, usually by narrowing it (drop the unsupported number, qualifier, scope or comparison). Change only that part; keep the rest of the sentence, its role in the paragraph and its citation markers (you may remove one, never add a new number; a sentence cites at most {{ReviewWriter.MaxReferencesPerSentence}}).
                    - "drop_citation": the sentence is fine without the flagged paper; the flagged citation will be removed.
                    - "delete": the sentence cannot be supported and should be removed.

                    {{RoleRule(group.Key)}}

                    {{PromptSafety.DataOnlyNotice}}

                    {{PromptSafety.Wrap(data.ToString(), "the flagged sentences and the cited papers' evidence")}}

                    Respond ONLY with a minified JSON object:
                    {"repairs":[{"id":1,"action":"rewrite","sentence":"the corrected sentence with its [n] markers","reason":"one short sentence"}]}
                    """;
                try
                {
                    var answer = await LlmJson.GetAsync<RepairAnswer>(chat, prompt, LlmJson.JsonMode(0.0), a =>
                        a.Repairs == null ? "repairs must be a list." :
                        a.Repairs.Any(r => !LlmJson.OneOf(r.Action, "rewrite", "drop_citation", "delete")) ? "each action must be rewrite, drop_citation or delete." : null);
                    return new RepairBatch(group.Key, items, answer.Repairs!, null);
                }
                catch (Exception ex)
                {
                    return new RepairBatch(group.Key, items, new List<RepairItem>(), $"Repair call failed ({ex.GetType().Name}).");
                }
            }
            finally { throttle.Release(); }
        })).ToList();

        var texts = fields.ToDictionary(f => f.Field, f => f.Text);
        var rewrites = new List<(string Field, string Original, string Replacement, int Log)>();
        foreach (var task in work)
        {
            var (field, items, answers, error) = await task;
            foreach (var item in items)
            {
                var flaggedRefs = item.Checks.Select(c => c.Reference).Distinct().ToList();
                string verdicts = string.Join(", ", item.Checks.Select(c => $"[{c.Reference}] {c.Verdict}"));
                var answer = answers.FirstOrDefault(a => a.Id == item.Id);
                if (answer == null)
                {
                    repairs.Add(new CitationRepair(field, item.Sentence, item.Sentence, "none", flaggedRefs, verdicts, error ?? "No repair was proposed; the sentence is unchanged."));
                    continue;
                }
                string action = answer.Action.Trim().ToLowerInvariant();
                string replacement;
                if (action == "delete") replacement = "";
                else if (action == "drop_citation")
                {
                    if (!CanDrop(item.Sentence, flaggedRefs))
                    {
                        repairs.Add(new CitationRepair(field, item.Sentence, item.Sentence, "not applied", flaggedRefs, verdicts,
                            "The citation is part of the sentence (the sentence names the source), so dropping it would break the sentence; the sentence is unchanged and keeps its verdict."));
                        continue;
                    }
                    if (DropBreaks(item.Sentence, flaggedRefs) is { } breaks)
                    {
                        repairs.Add(new CitationRepair(field, item.Sentence, item.Sentence, "not applied", flaggedRefs, verdicts, breaks));
                        continue;
                    }
                    if (DropCitations(item.Sentence, flaggedRefs) is not { } dropped)
                    {
                        repairs.Add(new CitationRepair(field, item.Sentence, item.Sentence, "not applied", flaggedRefs, verdicts,
                            "Dropping the citation would leave the clause only it backs in the sentence without a citation, and the clause cannot be cut on its own; the sentence is unchanged and keeps its verdict."));
                        continue;
                    }
                    replacement = dropped;
                }
                else
                {
                    replacement = ProseCleaner.DropRepeatedCitations(MethodsSectionWriter.StripMarkdownEmphasis((answer.Sentence ?? "").Trim()));
                    var original = CitationSupportChecker.ReferencesIn(item.Sentence).ToHashSet();
                    var added = CitationSupportChecker.ReferencesIn(replacement).Where(r => !original.Contains(r) || r > referenceCount).ToList();
                    if (replacement.Length == 0 || added.Count > 0)
                    {
                        repairs.Add(new CitationRepair(field, item.Sentence, item.Sentence, "rejected", flaggedRefs, verdicts,
                            replacement.Length == 0 ? "The rewrite was empty; the sentence is unchanged." : $"The rewrite added citations {string.Join(", ", added)}; the sentence is unchanged."));
                        continue;
                    }
                }

                if (replacement.Length > 0 && CitationSupportChecker.ReferencesIn(replacement).Count == 0 && ReviewWriter.UncitedAttribution(replacement, designsAllowed: NamesKindsOfStudy(field)) != null)
                {
                    repairs.Add(new CitationRepair(field, item.Sentence, item.Sentence, "not applied", flaggedRefs, verdicts,
                        $"The proposed {action.Replace('_', ' ')} leaves the sentence with no citation, yet it still reads as a finding of a source; the sentence is unchanged and keeps its verdict."));
                    continue;
                }
                if (replacement == item.Sentence)
                {
                    repairs.Add(new CitationRepair(field, item.Sentence, item.Sentence, "not applied", flaggedRefs, verdicts,
                        $"The proposed {action.Replace('_', ' ')} left the sentence unchanged; the sentence keeps its verdict." +
                        (string.IsNullOrWhiteSpace(answer.Reason) ? "" : $" The model's reason was: {answer.Reason.Trim()}")));
                    continue;
                }

                string current = texts[field];
                int at = current.IndexOf(item.Sentence, StringComparison.Ordinal);
                if (at < 0)
                {
                    repairs.Add(new CitationRepair(field, item.Sentence, item.Sentence, "not applied", flaggedRefs, verdicts, "The sentence was not found in the section text."));
                    continue;
                }
                string updated = current[..at] + replacement + current[(at + item.Sentence.Length)..];
                if (replacement.Length == 0) updated = Regex.Replace(updated, @"[ \t]{2,}", " ");
                texts[field] = updated.Trim();
                if (action == "rewrite" && replacement.Length > 0) rewrites.Add((field, item.Sentence, replacement, repairs.Count));
                repairs.Add(new CitationRepair(field, item.Sentence, replacement, action, flaggedRefs, verdicts, (answer.Reason ?? "").Trim()));
            }
        }

        var newFields = fields.Select(f => (f.Field, texts[f.Field])).ToList();

        var previous = results.GroupBy(r => (r.Field, r.Sentence, r.Reference)).ToDictionary(g => g.Key, g => g.First());
        var cited = newFields.SelectMany(f => CitationSupportChecker.ExtractCitedSentences(f.Item2, f.Field)).ToList();
        var merged = new List<CitationSupportResult>();
        var toCheck = new List<CitedSentence>();
        foreach (var s in cited)
        {
            var unchecked_ = new List<int>();
            foreach (var r in s.References)
            {
                if (previous.TryGetValue((s.Field, s.Sentence, r), out var old))
                {
                    old.SentenceIndex = s.SentenceIndex;
                    merged.Add(old);
                }
                else unchecked_.Add(r);
            }
            if (unchecked_.Count > 0) toCheck.Add(new CitedSentence(s.Field, s.SentenceIndex, s.Sentence, unchecked_));
        }
        var fresh = new List<CitationSupportResult>();
        if (toCheck.Count > 0)
        {
            using (LlmStage.Begin("citation-check"))
                fresh = await CitationSupportChecker.CheckAsync(chat, toCheck, papers, verifiedFindings: findings, parallelism: parallelism, secondCheck: secondCheck,
                    review: review, cache: cache);
            merged.AddRange(fresh);
        }

        bool reverted = false;
        foreach (var w in rewrites)
        {
            var worse = fresh.Where(r => r.Field == w.Field && r.Sentence == w.Replacement)
                .Where(r => previous.TryGetValue((w.Field, w.Original, r.Reference), out var old) &&
                            CitationSupportChecker.Rank(r.Verdict) < CitationSupportChecker.Rank(old.Verdict))
                .Select(r => $"[{r.Reference}] {previous[(w.Field, w.Original, r.Reference)].Verdict} → {r.Verdict}").ToList();
            if (worse.Count == 0) continue;
            string current = texts[w.Field];
            int at = current.IndexOf(w.Replacement, StringComparison.Ordinal);
            if (at < 0) continue;
            texts[w.Field] = current[..at] + w.Original + current[(at + w.Replacement.Length)..];
            repairs[w.Log] = repairs[w.Log] with
            {
                After = w.Original,
                Action = "reverted",
                Note = $"The rewrite \"{w.Replacement}\" made citations it kept worse ({string.Join(", ", worse)}), so the sentence was put back as it was and keeps its first verdicts.",
            };
            reverted = true;
        }
        if (reverted)
        {
            newFields = fields.Select(f => (f.Field, texts[f.Field])).ToList();
            var known = new Dictionary<(string, string, int), CitationSupportResult>(previous);
            foreach (var r in fresh) known[(r.Field, r.Sentence, r.Reference)] = r;
            merged = new List<CitationSupportResult>();
            foreach (var s in newFields.SelectMany(f => CitationSupportChecker.ExtractCitedSentences(f.Item2, f.Field)))
                foreach (var r in s.References)
                    if (known.TryGetValue((s.Field, s.Sentence, r), out var result))
                    {
                        result.SentenceIndex = s.SentenceIndex;
                        merged.Add(result);
                    }
        }
        var ordered = merged.OrderBy(r => r.Field).ThenBy(r => r.SentenceIndex).ThenBy(r => r.Reference).ToList();
        return (newFields, ordered, repairs);
    }
}
