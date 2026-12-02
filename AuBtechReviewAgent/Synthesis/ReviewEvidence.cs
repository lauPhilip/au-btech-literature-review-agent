using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AuBtechReviewAgent;

/// <summary>One finding of a source whose quote was found in the source's own text, in code.</summary>
public sealed record EvidenceFinding(string Id, string Value, string Quote);

/// <summary>
/// One numbered source a review writes from: its reference line, a line on what kind of source it is, its
/// quote-verified findings, and its text (a paper's full text or abstract, or a grey source's kept page text).
/// </summary>
public sealed class EvidenceSource
{
    public int Reference { get; init; }
    public string Title { get; init; } = "";

    /// <summary>The source's line in the reference list, built in code; null when the source is not in the list.</summary>
    public string? ReferenceLine { get; init; }

    /// <summary>What kind of source it is, for the writer (a study's type and method, a grey source's kind and tier); null when unknown.</summary>
    public string? Profile { get; init; }
    public IReadOnlyList<EvidenceFinding> Findings { get; init; } = Array.Empty<EvidenceFinding>();

    /// <summary>The labels of every code of the source, in or out of a theme.</summary>
    public IReadOnlyList<string> Codes { get; init; } = Array.Empty<string>();

    /// <summary>The source's text: its chunks, for excerpts and the citation check, and its abstract.</summary>
    public ReferencedPaper? Text { get; init; }

    /// <summary>
    /// Why the source is weak evidence on its own, written in code (a study that is not empirical or meets few appraisal
    /// criteria, a 3rd-tier grey source); null when it is not. The front matter may not open on such a source alone as
    /// established fact (<see cref="ReviewWriter.WeakOpeningProblem"/>).
    /// </summary>
    public string? Weak { get; init; }

    /// <summary>
    /// True when the source's design cannot show cause (cross-sectional, qualitative, descriptive, case study), false when it can
    /// or is not known, null when the module gives no design (<see cref="StudyDesign"/>, issue #847).
    /// </summary>
    public bool? CannotShowCause { get; init; }
}

/// <summary>One theme the review reports: its sources, and the codes that put each source in it.</summary>
public sealed class EvidenceTheme
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public IReadOnlyList<int> Sources { get; init; } = Array.Empty<int>();

    /// <summary>The labels of the codes that put each source in this theme.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>> Codes { get; init; } = new Dictionary<int, IReadOnlyList<string>>();

    /// <summary>
    /// The ids of the findings that put each source in this theme. A source's block in the theme lists only these findings,
    /// so a study that fits the theme with one finding does not bring its other results along (issue #745). Empty, for the
    /// whole theme or for one source, when the module gives none; then the block lists all its findings, as before.
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>> FindingIds { get; init; } = new Dictionary<int, IReadOnlyList<string>>();

    /// <summary>
    /// Facts about the theme's sources, counted in code, for the writer of its subsection (issue #146): what they were
    /// read from and how they were designed. Empty when the module gives none; then the prompt has no such line.
    /// </summary>
    public string Facts { get; init; } = "";

    /// <summary>The research questions the theme answers, with their text ("RQ1: ..."); empty when it answers none named.</summary>
    public string Question { get; init; } = "";
}

/// <summary>
/// The evidence a review writes from, in one shape for every kind of review (module design M7): the numbered
/// sources with their verified findings and text, and the themes with their sources and codes. A module fills it
/// from its own extraction and coding; the shared writing steps read only this, so the text of a systematic review
/// and of a multivocal review is grounded in the same way. Nothing in it is written by the model unchecked: findings
/// carry quotes found in the source, themes list sources in code, reference lines are built in code.
/// </summary>
public sealed class ReviewEvidence
{
    /// <summary>What the review is called in prompts, e.g. "systematic literature review".</summary>
    public string ReviewName { get; init; } = CitationRepairer.DefaultReview;

    /// <summary>What a source is called in prompts, e.g. "STUDY".</summary>
    public string SourceLabel { get; init; } = "STUDY";
    public IReadOnlyList<EvidenceSource> Sources { get; init; } = Array.Empty<EvidenceSource>();
    public IReadOnlyList<EvidenceTheme> Themes { get; init; } = Array.Empty<EvidenceTheme>();

    /// <summary>Facts about the evidence base, written in code, for the limitations of the discussion.</summary>
    public string BaseFacts { get; init; } = "";

    /// <summary>
    /// Sources the synthesis left out of every theme, with the reason (issue #166). The discussion and the closing
    /// sections are told which they are, and may not use them as evidence. Empty when the module gives none.
    /// </summary>
    public IReadOnlyList<UncodedStudy> LeftOut { get; init; } = Array.Empty<UncodedStudy>();

    /// <summary>
    /// The certainty of each answer as far as it can be rated before the answers are written, from the themes mapped to each
    /// question (issue #847); the answers are held to it. Null when the module rates none.
    /// </summary>
    public IReadOnlyList<AnswerCertainty>? AnswerCertainty { get; init; }

    /// <summary>
    /// The sources that are themselves reviews of other studies, by reference number with their kind ("systematic review"),
    /// decided in code (<see cref="SecondaryStudy"/>, issue #850). The discussion sets the findings against them as earlier
    /// reviews. Empty when the module gives none, so the prompt is as before.
    /// </summary>
    public IReadOnlyDictionary<int, string> SecondaryStudies { get; init; } = new Dictionary<int, string>();

    private Dictionary<int, EvidenceSource>? _byReference;
    private Dictionary<int, EvidenceSource> ByReference => _byReference ??= Sources.ToDictionary(s => s.Reference);

    public EvidenceSource? Source(int reference) => ByReference.GetValueOrDefault(reference);

    /// <summary>Whether a cited source's design cannot show cause (<see cref="EvidenceSource.CannotShowCause"/>); null for a source with no design.</summary>
    public bool? CannotShowCause(int reference) => Source(reference)?.CannotShowCause;

    /// <summary>Whether the module gives a design for any source, so a rule on design has something to read.</summary>
    public bool DesignsKnown => Sources.Any(s => s.CannotShowCause != null);

    /// <summary>The sources that are weak evidence on their own, with the reason (<see cref="EvidenceSource.Weak"/>).</summary>
    public IReadOnlyDictionary<int, string> WeakSources() =>
        Sources.Where(s => s.Weak != null).GroupBy(s => s.Reference).ToDictionary(g => g.Key, g => g.First().Weak!);

    /// <summary>The reference-list lines of the given sources, in number order.</summary>
    public string ReferenceLines(IEnumerable<int> references) =>
        string.Join("\n", references.OrderBy(r => r).Select(r => $"[{r}] - {(ByReference.TryGetValue(r, out var s) && s.ReferenceLine != null ? s.ReferenceLine : "(citation unavailable)")}"));

    public string ReferenceLines() => ReferenceLines(Sources.Where(s => s.ReferenceLine != null).Select(s => s.Reference));

    /// <summary>
    /// What the writer gets for one source of a theme: its profile, its codes in the theme, its verified findings
    /// (or its abstract when it has none) and a few excerpts of its text chosen by the theme's words.
    /// In a theme, the block lists only the findings that put the source in it (<see cref="EvidenceTheme.FindingIds"/>).
    /// A <paramref name="lean"/> block (<see cref="WritingProfile.LeanEvidence"/>) also leaves out the codes line when every
    /// code is already the value of a listed finding, and carries one excerpt of at most <see cref="LeanExcerptCharacters"/>
    /// characters, cut on sentence ends, instead of <paramref name="excerpts"/> whole chunks. Every finding listed still
    /// carries its verified quote; the citation check still reads the whole text.
    /// </summary>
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
            findings = findings.Where(f => inTheme.Contains(f.Id, StringComparer.OrdinalIgnoreCase)).ToList();
        bool codesRepeatFindings = lean && findings.Count > 0 && codes.All(c => findings.Any(f => f.Value == c));
        if (codes.Count > 0 && !codesRepeatFindings) sb.AppendLine($"Codes{(theme == null ? "" : " in this theme")}: {string.Join("; ", codes)}");
        foreach (var f in findings) sb.AppendLine($"Finding {f.Id}: {f.Value} (verbatim: \"{f.Quote}\")");
        if (findings.Count == 0 && text != null && !string.IsNullOrWhiteSpace(text.Abstract))
            sb.AppendLine($"Abstract: {text.Abstract.Trim()}");
        if (text != null && excerpts > 0)
        {
            var terms = TextRelevance.Terms($"{theme?.Name} {theme?.Description} {string.Join(" ", codes)}");
            // A lean theme block carries one short excerpt, the stretch of whole sentences most relevant to the theme.
            var chosen = lean && theme != null
                ? GroundingContextBuilder.SelectChunks(text.Chunks.SelectMany(c => Excerpts(c, LeanExcerptCharacters)).ToList(), terms, 1)
                : GroundingContextBuilder.SelectChunks(text.Chunks, terms, excerpts);
            foreach (var chunk in chosen)
                sb.AppendLine($"[{reference}, page {chunk.PageNumber}]: {chunk.Text}");
        }
        return sb.ToString();
    }

    /// <summary>The most characters of the one excerpt in a lean theme block (<see cref="WritingProfile.LeanEvidence"/>).</summary>
    public const int LeanExcerptCharacters = 700;

    /// <summary>
    /// A chunk cut into excerpts of whole sentences of at most <paramref name="most"/> characters, each copied from the
    /// chunk; a single sentence longer than that is cut at the last space before the limit.
    /// </summary>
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

    /// <summary>The quotes of each source's verified findings, by reference number, for the citation check.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>> VerifiedQuotes() => Sources
        .ToDictionary(s => s.Reference, s => (IReadOnlyList<string>)s.Findings.Select(f => f.Quote).ToList());
}
