using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The abstract states what the studies found and says how certain the answer is once (issue #987). Run 63e454a5's
// abstract read "Strong evaluators may achieve only moderate performance on safety classification, and unsafe behavior
// rates may range widely across models", where the results give measured figures (76.7 % F1; 49.06 % to 72.72 % unsafe
// behaviour), and four of its sentences hedged with "may", so no finding stood out. A measured figure is what a study
// found; low certainty belongs to the answer, not to each figure. So a sentence may not give a measured figure (a
// number with a per cent sign or word, "76.7 %", "12 percent", or a decimal, "0.82") and hedge it with "may", "might"
// or "could", and at most MaxHedgedAbstractSentences sentences hedge at all: a plain abstract hedges its reading of
// what the findings mean and perhaps one more sentence. "Could not" states a fact ("the full text could not be
// retrieved") and is no hedge. The prompt asks for the certainty sentence only when the answers are rated. Both checks
// are soft: the abstract is sent back for them, then kept with a note on file. The rule also forbids a reason of the
// model's own for a rating (CertaintyReasonRule, #1151).
public static partial class ReviewWriter
{
    public const int MaxHedgedAbstractSentences = 2;

    private static readonly Regex ModalHedge = new(@"\b(?:may|might|could)\b(?!\s+not\b|n't)", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    private static readonly Regex MeasuredFigure = new(@"\d(?:[.,]\d+)?\s*(?:%|per\s?cent\b)|(?<![\d.])\d+\.\d+(?!\.?\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    public static string AbstractHedgeRule(IReadOnlyList<AnswerCertainty>? certainty)
    {
        string figures = $" A figure a study measured (a percentage, a score or a range) is what that study found: state it as the study reported it (\"one study reported 76.7% F1\"), never with \"may\", \"might\" or \"could\". At most {MaxHedgedAbstractSentences} sentences use \"may\", \"might\" or \"could\"; code sends back an abstract with more, or with a hedged figure.";
        if (certainty == null || !certainty.Any(c => c.Level != null)) return figures;
        return figures + " Say how certain the evidence is once, in one sentence about the answer to the question (\"The evidence for these answers is of low certainty.\"), and never on each finding. " +
               "Only the review's reading of what the findings mean together is hedged, with \"suggest\" or \"point to\", never \"show that\", \"demonstrate\", \"prove\", \"establish\", \"confirm\", \"require\" or \"must\"" +
               (NoHighCertainty(certainty) ? "" : ", unless it rests on an answer of high certainty") + "." + CertaintyReasonRule + " " + ReportedFactRule;
    }

    public static string? AbstractHedgeProblem(string? text)
    {
        var sentences = CitationSupportChecker.SplitSentences(text ?? "").Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        if (sentences.FirstOrDefault(s => MeasuredFigure.IsMatch(s) && ModalHedge.IsMatch(s)) is { } figure)
            return $"the abstract: \"{figure}\" hedges a measured figure with \"{ModalHedge.Match(figure).Value}\". A figure a study measured is what it found: state it as the study reported it, without \"may\", \"might\" or \"could\".";
        var hedged = sentences.Where(s => ModalHedge.IsMatch(s)).ToList();
        if (hedged.Count <= MaxHedgedAbstractSentences) return null;
        return $"the abstract: {hedged.Count} sentences hedge with \"may\", \"might\" or \"could\" ({string.Join(" ", hedged.Take(3).Select(s => $"\"{s}\""))}), so every finding reads as equally unsure. " +
               $"State what the studies found as found, say how certain the evidence is once, about the answer, and use \"may\", \"might\" or \"could\" in at most {MaxHedgedAbstractSentences} sentences.";
    }
}
