using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Holds a "supported" citation verdict to the specific elements of the attributed claim (issue #1152). In the benchmark
// reruns of 7 December 2026 general quotes passed specific claims: "the fifth percentile across 100 runs" where the
// source says 100 machines, reinforcement learning for a study that uses a language model with evolutionary search, and
// LLMs for studies of BiLSTM and BERT models. A supported verdict becomes partly supported, with the missing element
// named in the reason, when the attributed clause gives a number that no excerpt gives, a number with a counted noun
// ("100 runs") that no excerpt pairs with that number, or a named method that no excerpt names. Years (1900 to 2099),
// version numbers such as 4.0 and numbers glued to letters (GPT-4, F1) are not checked, and a method is matched with its
// usual short form (large language model and LLM). Every excerpt the model was shown counts, the abstract included.
public static class ClaimElementCheck
{
    private static readonly Regex Number = new(
        @"(?<![\p{L}\d.,\-])(?<n>\d+(?:[.,]\d+)?)(?![\d\p{L}])(?:\s*(?<pct>%)|\s+(?<noun>\p{L}{3,}))?",
        RegexOptions.CultureInvariant);

    private static readonly HashSet<string> NotCounted = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "to", "the", "for", "with", "from", "per", "than", "out", "times", "fold", "percent", "more", "less",
        "fewer", "most", "least", "each", "all", "other", "different", "new", "such", "were", "was", "are", "studies", "study",
        "papers", "sources", "included", "cases", "years", "year",
    };

    private static readonly (string Name, Regex Pattern)[] Methods =
    {
        ("reinforcement learning", new Regex(@"\breinforcement[\s-]learning\b|\bRL\b", RegexOptions.IgnoreCase)),
        ("large language models", new Regex(@"\blarge[\s-]language[\s-]models?\b|\bLLMs?\b", RegexOptions.IgnoreCase)),
        ("graph neural networks", new Regex(@"\bgraph[\s-]neural[\s-]networks?\b|\bGNNs?\b", RegexOptions.IgnoreCase)),
        ("genetic algorithms", new Regex(@"\bgenetic[\s-]algorithms?\b|\bGAs?\b(?=\s)", RegexOptions.CultureInvariant)),
        ("federated learning", new Regex(@"\bfederated[\s-]learning\b", RegexOptions.IgnoreCase)),
        ("digital twins", new Regex(@"\bdigital[\s-]twins?\b", RegexOptions.IgnoreCase)),
        ("transformers", new Regex(@"\btransformer(?:s|[\s-]based)?\b", RegexOptions.IgnoreCase)),
    };

    public static string? Missing(string? attributed, IEnumerable<string> excerpts)
    {
        string claim = Regex.Replace(attributed ?? "", @"\s*\[[^\]]*\]", "");
        string evidence = string.Join("\n", excerpts);
        foreach (Match m in Number.Matches(claim))
        {
            string n = m.Groups["n"].Value;
            if (IsYear(n) || n.EndsWith(".0", StringComparison.Ordinal)) continue;
            string number = $@"(?<![\d.,])(?:{Regex.Escape(n)}|{Regex.Escape(n.Replace(',', '.'))})(?![\d]|[.,]\d)";
            if (!Regex.IsMatch(evidence, number)) return $"The excerpts do not give the figure {n}{(m.Groups["pct"].Success ? "%" : "")}.";
            string noun = m.Groups["noun"].Value;
            if (noun.Length == 0 || NotCounted.Contains(noun)) continue;
            string stem = Regex.Escape(noun.Length > 5 ? noun[..^2] : noun.TrimEnd('s'));
            if (!Regex.IsMatch(evidence, $@"{number}\s*(?:[\p{{L}}-]+\s+){{0,2}}{stem}", RegexOptions.IgnoreCase))
                return $"The excerpts give {n}, but not as {n} {noun}.";
        }
        foreach (var (name, pattern) in Methods)
            if (pattern.IsMatch(claim) && !pattern.IsMatch(evidence))
                return $"The excerpts do not name {name}.";
        return null;
    }

    private static bool IsYear(string n) => n.Length == 4 && int.TryParse(n, out int y) && y is >= 1900 and <= 2099;
}
