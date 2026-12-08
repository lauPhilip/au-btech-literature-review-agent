using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The citation support check closes the gap the range validator leaves open: a citation can point at a real reference
// that does not say what the sentence claims. This part holds the verdicts and the text helpers the check and the pages
// share; the model call is in CitationSupportChecker.Check.cs. Nothing is removed from the report here; the results are an
// audit for the human reviewer. CheckPromptVersion is part of the cache key and is raised whenever the check prompt
// changes (v2: a lead-in frames each source, #984). Rank orders verdicts for the second-check rule: only verified support
// counts.
//
// The part of a sentence attributed to a reference is the text between the previous citation marker (or the start of the
// sentence) and its own marker. Text after the last marker, three words or more, is the review's own interpretation and is
// attributed to no paper. A clause too short to stand alone ("Studies [3] show ...") falls back to the sentence up to the
// marker, then to the whole sentence. A lead-in before a colon or a spaced dash, four words or more, frames every later
// clause (#984: in run 63e454a5 such a lead-in joined two sources under one claim, and the check passed a coverage figure
// from a paper on hardware-in-the-loop testing under a claim about human oversight). The sentence split is the one the
// Review Output page uses, so a clicked [n] in sentence i finds the verdict recorded for sentence i; ranges like [2-4] are
// expanded. A list whose citations follow it in a row with "respectively" ("A, B and C are reported [1], [2] and [3]
// respectively") gives each citation its own item, when the items and the one-reference markers are as many, so each
// paper is judged on its item and not on the whole list (#1148, Tasarsu 26fb8662).
//
// The quote match compares letters and digits only, lower case, after Unicode normalisation: PDF text has line-break
// hyphens, ligatures, odd quotes and spacing that a model does not reproduce, so a faithful quote matches while a
// paraphrase does not. A quote needs at least 15 such characters and must occur as one run of text, not across a sentence
// end or paragraph break it does not have (#606, QuoteSpan). Models often shorten a quote with "..."; every part must then
// occur in order, with a short gap inside one paragraph. Parts shorter than 10 letters are ignored, so an ellipsis cannot
// turn a quote into loose keywords, and a joining word after an ellipsis ("... and use tools") is the model's glue, not
// part of the source. The text's canonical form is made before the quote is read, as before, so a text that cannot be
// normalised refuses first.
public static partial class CitationSupportChecker
{
    public const string Supported = "supported";
    public const string Partial = "partially_supported";
    public const string NotSupported = "not_supported";
    public const string Unverifiable = "unverifiable";

    public const string CheckPromptVersion = "citation-check-v3";

    public sealed class CachedAnswer { public string Text { get; set; } = ""; }
    public const string InsufficientEvidence = "insufficient_evidence";

    public static int Rank(string verdict) => verdict switch { Supported => 2, Partial => 1, _ => 0 };

    public static string AttributedClause(string sentence, int reference)
    {
        var markers = MarkerPattern.Matches(sentence).Cast<Match>().ToList();
        string Plain(string t) => Regex.Replace(MarkerPattern.Replace(t, ""), @"\s{2,}", " ").Trim();
        int index = markers.FindIndex(m => ReferencesIn(m.Value).Contains(reference));
        if (index < 0) return Plain(sentence);
        if (RespectiveItem(sentence, markers, index) is { } item) return item;
        int start = index == 0 ? 0 : markers[index - 1].Index + markers[index - 1].Length;
        string clause = sentence[start..markers[index].Index];
        clause = Regex.Replace(clause, @"^[\s,;:.\u2014\u2013-]*(and|or|while|whereas|but|yet|with|from|to|as well as)?\s+", "", RegexOptions.IgnoreCase);
        clause = Plain(clause).Trim(' ', ',', ';', ':', '\u2014', '\u2013', '-');
        if (index > 0 && clause.Length > 0 && LeadIn(sentence, markers[0].Index) is { } frame) return $"{Plain(frame)}: {clause}";
        if (clause.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 4)
            clause = Plain(sentence[..markers[index].Index]).Trim(' ', ',', ';', ':');
        if (clause.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 4) clause = Plain(sentence);
        return clause;
    }

    private static string? RespectiveItem(string sentence, List<Match> markers, int index)
    {
        if (markers.Count < 2 || !Regex.IsMatch(sentence[(markers[^1].Index + markers[^1].Length)..], @"^[\s,]*respectively\b", RegexOptions.IgnoreCase)) return null;
        if (markers.Any(m => ReferencesIn(m.Value).Count != 1)) return null;
        if (markers.Zip(markers.Skip(1), (a, b) => sentence[(a.Index + a.Length)..b.Index]).Any(gap => !Regex.IsMatch(gap, @"^[\s,]*(?:and\s+)?$"))) return null;
        string list = Regex.Replace(sentence[..markers[0].Index], @"\s{2,}", " ").Trim();
        var items = Regex.Split(list, @",\s+and\s+|,\s+|\s+and\s+");
        return items.Length == markers.Count ? $"{items[index].Trim()} (the item of the list \"{list}\" that this paper is cited for, respectively)" : null;
    }

    public static string? LeadIn(string sentence, int firstMarker)
    {
        var match = LeadInEnd().Match(sentence[..Math.Clamp(firstMarker, 0, sentence.Length)]);
        if (!match.Success) return null;
        string frame = sentence[..match.Index].Trim();
        return frame.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 4 ? frame : null;
    }

    [GeneratedRegex(@":\s|\s[\u2014\u2013]\s")]
    private static partial Regex LeadInEnd();

    public static string? UnattributedTail(string sentence)
    {
        var markers = MarkerPattern.Matches(sentence).Cast<Match>().ToList();
        if (markers.Count == 0) return null;
        var last = markers[^1];
        string tail = sentence[(last.Index + last.Length)..].Trim().Trim(',', ';', ':', '.', ' ', '\u2014', '\u2013', '-');
        return tail.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 3 ? tail : null;
    }

    private static readonly Regex MarkerPattern = new(@"\[(\d+(?:\s*[,–-]\s*\d+)*)\]", RegexOptions.Compiled);

    public static IReadOnlyList<CitedSentence> ExtractCitedSentences(string text, string field)
    {
        var result = new List<CitedSentence>();
        if (string.IsNullOrWhiteSpace(text)) return result;

        var sentences = SplitSentences(text);
        for (int i = 0; i < sentences.Count; i++)
        {
            var refs = ReferencesIn(sentences[i]);
            if (refs.Count > 0) result.Add(new CitedSentence(field, i, sentences[i], refs));
        }
        return result;
    }

    public static IReadOnlyList<string> SplitSentences(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        return Regex.Split(text.Trim(), @"(?<=[.!?])\s+(?=[A-Z\[(""])").Select(s => s.Trim()).ToList();
    }

    public static IReadOnlyList<int> ReferencesIn(string sentence)
    {
        var refs = new SortedSet<int>();
        foreach (Match m in MarkerPattern.Matches(sentence))
        {
            foreach (var part in m.Groups[1].Value.Split(','))
            {
                var range = part.Split(new[] { '-', '–' }, StringSplitOptions.TrimEntries);
                if (range.Length == 2 && int.TryParse(range[0], out int a) && int.TryParse(range[1], out int b) && b >= a && b - a < 50)
                    for (int n = a; n <= b; n++) refs.Add(n);
                else if (int.TryParse(part.Trim(), out int single))
                    refs.Add(single);
            }
        }
        return refs.ToList();
    }

    public static IReadOnlyList<(string Text, bool IsMarker)> SplitMarkers(string sentence)
    {
        var parts = new List<(string, bool)>();
        int pos = 0;
        foreach (Match m in MarkerPattern.Matches(sentence))
        {
            if (m.Index > pos) parts.Add((sentence[pos..m.Index], false));
            parts.Add((m.Value, true));
            pos = m.Index + m.Length;
        }
        if (pos < sentence.Length) parts.Add((sentence[pos..], false));
        return parts;
    }

    public static bool QuoteOccursIn(string? quote, string? excerpt) => QuoteOccursIn(quote, CanonicalText.Of(excerpt));

    public static bool QuoteOccursIn(string? quote, CanonicalText excerpt)
    {
        if (string.IsNullOrWhiteSpace(quote) || excerpt.IsBlank) return false;
        _ = excerpt.Value;

        var parts = Ellipsis().Split(quote)
            .Select((p, i) => i == 0 ? p : Glue().Replace(p, ""))
            .Select(p => (Raw: p, Canon: Canonical(p))).Where(p => p.Canon.Length > 0).ToList();
        if (parts.Count > 1) parts = parts.Where(p => p.Canon.Length >= 10).ToList();
        if (parts.Count == 0 || parts.Sum(p => p.Canon.Length) < 15) return false;
        return QuoteSpan.Place(parts, excerpt);
    }

    [GeneratedRegex(@"\.{3}|…")]
    private static partial Regex Ellipsis();

    [GeneratedRegex(@"^[\s,;:]*(and|or|but)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex Glue();

    public static string Canonical(string s)
    {
        string text = ReviewInputGuard.WithoutInvalidCodePoints(s).Normalize(System.Text.NormalizationForm.FormKC).ToLowerInvariant();
        var sb = new StringBuilder(text.Length);
        foreach (char c in text) if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }
}
