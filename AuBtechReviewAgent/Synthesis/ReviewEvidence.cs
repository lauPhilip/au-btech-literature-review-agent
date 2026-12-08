using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

// The evidence a review writes from, in one shape for every kind of review (module design M7): the numbered sources
// with their verified findings and text, and the themes with their sources and codes. A module fills it from its own
// extraction and coding; the shared writing steps read only this, so the text of a systematic review and of a
// multivocal review is grounded in the same way. Nothing in it is written by the model unchecked: a finding carries a
// quote found in the source's own text in code, themes list sources in code, and reference lines are built in code. The
// words for the review and for one source in the prompts ("systematic literature review", "STUDY") come with it.
//
// A source has its reference line (null when it is not in the list), a line on what kind of source it is (a study's
// type and method, a grey source's kind and tier), the labels of all its codes, and its text (chunks for excerpts and
// the citation check, and its abstract). Weak says, in code, why a source is weak evidence on its own (a study that is
// not empirical or meets few appraisal criteria, a 3rd-tier grey source); the front matter may not open on such a
// source alone as established fact (ReviewWriter.WeakOpeningProblem). CannotShowCause is true for a design that cannot
// show cause (cross-sectional, qualitative, descriptive, case study) and null when the module gives no design
// (StudyDesign, issue #847).
//
// A theme has its sources, the codes that put each source in it, the research questions it answers ("RQ1: ..."), and
// facts about its sources counted in code (what they were read from and how they were designed, issue #146). It also
// has the ids of the findings that put each source in it: a source's block in the theme lists only these, so a study
// that fits with one finding does not bring its other results along (issue #745); without them the block lists all
// findings, as before. The evidence base also carries facts for the limitations of the discussion, the sources the
// synthesis left out of every theme with the reason, which the discussion and closing sections may not use as evidence
// (issue #166), the certainty of each answer as far as it can be rated before the answers are written, which the
// answers are held to (issue #847), and the sources that are themselves reviews (SecondaryStudy, issue #850), which the
// discussion sets the findings against as earlier reviews. Each of these is empty or null when the module gives none,
// so the prompt is as before.
//
// The block for one source of a theme gives its profile, its codes in the theme, its verified findings (or its abstract
// when it has none) and a few excerpts of its text chosen by the theme's words. A lean block
// (WritingProfile.LeanEvidence) leaves out the codes line when every code is already the value of a listed finding, and
// carries one excerpt, the stretch of whole sentences most relevant to the theme, of at most LeanExcerptCharacters
// characters; a single sentence longer than that is cut at the last space before the limit. Every finding listed still
// carries its verified quote, and the citation check still reads the whole text. A finding marked Contrary (a result
// against the study's main finding, or the condition under which its results differ, issue #1181) is listed in every
// theme block of its source, with a label saying so, so the writer can explain why results differ.
public sealed record EvidenceFinding(string Id, string Value, string Quote, bool Contrary = false);

public sealed class EvidenceSource
{
    public int Reference { get; init; }
    public string Title { get; init; } = "";

    public string? ReferenceLine { get; init; }

    public string? Profile { get; init; }
    public IReadOnlyList<EvidenceFinding> Findings { get; init; } = Array.Empty<EvidenceFinding>();

    public IReadOnlyList<string> Codes { get; init; } = Array.Empty<string>();

    public ReferencedPaper? Text { get; init; }

    public string? Weak { get; init; }

    public bool? CannotShowCause { get; init; }
}

public sealed class EvidenceTheme
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public IReadOnlyList<int> Sources { get; init; } = Array.Empty<int>();

    public IReadOnlyDictionary<int, IReadOnlyList<string>> Codes { get; init; } = new Dictionary<int, IReadOnlyList<string>>();

    public IReadOnlyDictionary<int, IReadOnlyList<string>> FindingIds { get; init; } = new Dictionary<int, IReadOnlyList<string>>();

    public string Facts { get; init; } = "";

    public string Question { get; init; } = "";
}

public sealed class ReviewEvidence
{
    public string ReviewName { get; init; } = CitationRepairer.DefaultReview;

    public string SourceLabel { get; init; } = "STUDY";
    public IReadOnlyList<EvidenceSource> Sources { get; init; } = Array.Empty<EvidenceSource>();
    public IReadOnlyList<EvidenceTheme> Themes { get; init; } = Array.Empty<EvidenceTheme>();

    public string BaseFacts { get; init; } = "";

    public IReadOnlyList<UncodedStudy> LeftOut { get; init; } = Array.Empty<UncodedStudy>();

    public IReadOnlyList<AnswerCertainty>? AnswerCertainty { get; init; }

    public IReadOnlyDictionary<int, string> SecondaryStudies { get; init; } = new Dictionary<int, string>();

    private Dictionary<int, EvidenceSource>? _byReference;
    private Dictionary<int, EvidenceSource> ByReference => _byReference ??= Sources.ToDictionary(s => s.Reference);

    public EvidenceSource? Source(int reference) => ByReference.GetValueOrDefault(reference);

    public bool? CannotShowCause(int reference) => Source(reference)?.CannotShowCause;

    public bool DesignsKnown => Sources.Any(s => s.CannotShowCause != null);

    public IReadOnlyDictionary<int, string> WeakSources() =>
        Sources.Where(s => s.Weak != null).GroupBy(s => s.Reference).ToDictionary(g => g.Key, g => g.First().Weak!);

    public string ReferenceLines(IEnumerable<int> references) =>
        string.Join("\n", references.OrderBy(r => r).Select(r => $"[{r}] - {(ByReference.TryGetValue(r, out var s) && s.ReferenceLine != null ? s.ReferenceLine : "(citation unavailable)")}"));

    public string ReferenceLines() => ReferenceLines(Sources.Where(s => s.ReferenceLine != null).Select(s => s.Reference));

    public string SourceBlock(int reference, EvidenceTheme? theme, int excerpts, bool lean = false)
    {
        var sb = new StringBuilder();
        var source = Source(reference);
        var text = source?.Text;
        sb.AppendLine($"{SourceLabel} [{reference}] {text?.Title}");
        if (!string.IsNullOrEmpty(source?.Profile)) sb.AppendLine(source.Profile);
        var codes = (theme == null ? source?.Codes : theme.Codes.GetValueOrDefault(reference)) ?? Array.Empty<string>();
        var findings = source?.Findings ?? Array.Empty<EvidenceFinding>();
        if (theme != null && theme.FindingIds.TryGetValue(reference, out var inTheme) && inTheme.Count > 0)
            findings = findings.Where(f => f.Contrary || inTheme.Contains(f.Id, StringComparer.OrdinalIgnoreCase)).ToList();
        bool codesRepeatFindings = lean && findings.Count > 0 && codes.All(c => findings.Any(f => f.Value == c));
        if (codes.Count > 0 && !codesRepeatFindings) sb.AppendLine($"Codes{(theme == null ? "" : " in this theme")}: {string.Join("; ", codes)}");
        foreach (var f in findings) sb.AppendLine($"Finding {f.Id}{(f.Contrary ? ContraryLabel : "")}: {f.Value} (verbatim: \"{f.Quote}\")");
        if (findings.Count == 0 && text != null && !string.IsNullOrWhiteSpace(text.Abstract))
            sb.AppendLine($"Abstract: {text.Abstract.Trim()}");
        if (text != null && excerpts > 0)
        {
            var terms = TextRelevance.Terms($"{theme?.Name} {theme?.Description} {string.Join(" ", codes)}");
            var chosen = lean && theme != null
                ? GroundingContextBuilder.SelectChunks(text.Chunks.SelectMany(c => Excerpts(c, LeanExcerptCharacters)).ToList(), terms, 1)
                : GroundingContextBuilder.SelectChunks(text.Chunks, terms, excerpts);
            foreach (var chunk in chosen)
                sb.AppendLine($"[{reference}, page {chunk.PageNumber}]: {chunk.Text}");
        }
        return sb.ToString();
    }

    public const string ContraryLabel = " (a result against the study's main finding, or the condition under which its results differ)";

    public const int LeanExcerptCharacters = 700;

    public static IEnumerable<DocumentChunk> Excerpts(DocumentChunk chunk, int most)
    {
        var sentences = System.Text.RegularExpressions.Regex.Split(chunk.Text.Trim(), @"(?<=[.!?])\s+").Where(x => x.Length > 0);
        var current = new StringBuilder();
        foreach (var sentence in sentences)
        {
            if (current.Length > 0 && current.Length + 1 + sentence.Length > most)
            {
                yield return chunk with { Text = current.ToString() };
                current.Clear();
            }
            string rest = sentence;
            while (current.Length == 0 && rest.Length > most)
            {
                int cut = rest.LastIndexOf(' ', most);
                if (cut <= 0) cut = most;
                yield return chunk with { Text = rest[..cut].TrimEnd() };
                rest = rest[cut..].TrimStart();
            }
            if (current.Length > 0) current.Append(' ');
            current.Append(rest);
        }
        if (current.Length > 0) yield return chunk with { Text = current.ToString() };
    }

    public IReadOnlyDictionary<int, IReadOnlyList<string>> VerifiedQuotes() => Sources
        .ToDictionary(s => s.Reference, s => (IReadOnlyList<string>)s.Findings.Select(f => f.Quote).ToList());
}
