using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The shared mechanics of sending a long kept text as passages (FormalExtractionText, GreyPageText): cutting it into
// passages, choosing the most relevant by shared words as the systematic review chooses its excerpts
// (GroundingContextBuilder.SelectChunks), and joining the chosen ones. TextForModel is what the model is given and, for
// the file, what that was (e.g. "14 of 83 passages of the full text (8,104 of 41,230 characters)"; null when the whole
// kept text was sent). A Passage is numbered from 1 and is a span of the kept text.
//
// A formal source's full text is cut at its blank-line paragraphs. A page text has one paragraph per line: lines are
// put together until a passage has at least the target length but no more than the most, and a longer line is cut at
// the last sentence end before the limit, or at a space when there is none in its second half. Chosen passages are
// joined in text order; passages next to each other are sent as the one span they make there, others are separated by
// Break, so no quote can join them and what lies between two breaks is copied from the kept text. QuoteFound looks for
// a quote (CitationSupportChecker.QuoteOccursIn) within one such stretch, made canonical once for every quote checked,
// so a quote found in what was sent is also found in the kept text the later checks read.
public sealed record TextForModel(string Text, string? Passages);

public readonly record struct Passage(int Number, int Start, int Length)
{
    public int End => Start + Length;
}

public static class PassageSelection
{
    public const string Break = "\n\n[passage break]\n\n";

    public static List<Passage> Paragraphs(string text)
    {
        var passages = new List<Passage>();
        int at = 0;
        while (at < text.Length)
        {
            int end = text.IndexOf("\n\n", at, StringComparison.Ordinal);
            if (end < 0) end = text.Length;
            Add(passages, text, at, end);
            at = end + 2;
        }
        return passages;
    }

    public static List<Passage> Lines(string text, int target = 300, int most = 600)
    {
        var passages = new List<Passage>();
        int start = 0, at = 0;
        while (at < text.Length)
        {
            int lineEnd = text.IndexOf('\n', at);
            if (lineEnd < 0) lineEnd = text.Length;
            if (lineEnd - at > most)
            {
                if (at > start) Add(passages, text, start, at - 1);
                foreach (var (from, to) in Pieces(text, at, lineEnd, most)) Add(passages, text, from, to);
                start = at = lineEnd + 1;
                continue;
            }
            if (at > start && lineEnd - start > most)
            {
                Add(passages, text, start, at - 1);
                start = at;
            }
            if (lineEnd - start >= target)
            {
                Add(passages, text, start, lineEnd);
                start = lineEnd + 1;
            }
            at = lineEnd + 1;
        }
        if (start < text.Length) Add(passages, text, start, text.Length);
        return passages;
    }

    public static IEnumerable<Passage> MostRelevant(string text, IReadOnlyList<Passage> candidates, HashSet<string> terms, int count)
    {
        var byNumber = candidates.ToDictionary(p => p.Number);
        return GroundingContextBuilder.SelectChunks(candidates.Select(p => new DocumentChunk("", p.Number, TextOf(text, p))).ToList(), terms, count)
            .Select(c => byNumber[c.PageNumber]);
    }

    public static string TextOf(string text, Passage p) => text.Substring(p.Start, p.Length);

    public static TextForModel Join(string text, IEnumerable<Passage> chosen, int total, string of)
    {
        var ordered = chosen.Distinct().OrderBy(p => p.Number).ToList();
        var spans = new List<(int Start, int End)>();
        for (int i = 0; i < ordered.Count; i++)
        {
            if (i > 0 && ordered[i].Number == ordered[i - 1].Number + 1) spans[^1] = (spans[^1].Start, ordered[i].End);
            else spans.Add((ordered[i].Start, ordered[i].End));
        }
        string sent = string.Join(Break, spans.Select(s => text[s.Start..s.End]));
        string Num(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
        return new TextForModel(sent, $"{ordered.Count} of {total} passages of {of} ({Num(ordered.Sum(p => p.Length))} of {Num(text.Length)} characters)");
    }

    public static bool QuoteFound(string? quote, string sent) => QuoteFound(quote, Spans(sent));

    public static bool QuoteFound(string? quote, IReadOnlyList<CanonicalText> spans) =>
        spans.Any(span => CitationSupportChecker.QuoteOccursIn(quote, span));

    public static IReadOnlyList<CanonicalText> Spans(string sent) =>
        sent.Contains(Break, StringComparison.Ordinal)
            ? sent.Split(Break).Select(CanonicalText.Of).ToList()
            : new[] { CanonicalText.Of(sent) };

    private static void Add(List<Passage> passages, string text, int from, int to)
    {
        while (from < to && char.IsWhiteSpace(text[from])) from++;
        while (to > from && char.IsWhiteSpace(text[to - 1])) to--;
        if (to > from) passages.Add(new Passage(passages.Count + 1, from, to - from));
    }

    private static IEnumerable<(int From, int To)> Pieces(string text, int from, int to, int most)
    {
        while (to - from > most)
        {
            int cut = text.LastIndexOf(". ", from + most - 1, most, StringComparison.Ordinal);
            if (cut > from + most / 2) cut += 1;
            else
            {
                cut = text.LastIndexOf(' ', from + most - 1, most);
                if (cut <= from + most / 2) cut = from + most;
            }
            yield return (from, cut);
            from = cut;
        }
        yield return (from, to);
    }
}
