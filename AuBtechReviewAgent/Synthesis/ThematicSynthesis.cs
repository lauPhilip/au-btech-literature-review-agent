using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The coding steps of the thematic synthesis, and the text written from its data. Every code must point at evidence
// that was verified in code: a key finding whose quote StudyExtractor found in the paper (by its finding id as shown to
// the model), or, for a study without such findings, a verbatim quote that is checked here. Studies are coded a batch
// at a time, and those that could not be coded are returned with the reason; with research questions a finding that
// bears only on one of them is still coded (the real runs dropped such codes). A reused answer passes the same check
// again: every study answered, every finding id one of its verified findings. Ids are kept in reference order, so the
// codebook reads the same on every run with the same answers. Themes are built from codes
// (ThematicSynthesis.Codebook.cs), and which studies belong to a theme is derived from its codes in code, not taken
// from the model. About one theme is asked per six studies, between 2 and maxThemes, and exactly one with one coded
// study (#967); a theme subsection is about one paragraph per four studies, 1 to 8.
//
// Every revision of a section (coverage fill, peer review) may not lose a study the section cited, may only cite
// numbers in the reference list, and may add no sentence that cites more than ReviewWriter.MaxReferencesPerSentence
// references. The overview paragraph, the sentence on how many included studies the text cites and PRISMA item 13d are
// written from the codebook with no model; a sentence never opens on a numeral (#746), the overview names the count of
// included studies once (#1340), and the citation checks' model is named only when it differs, so the text says which model did what. The coverage sentence lists, per theme, every
// study coded under it that its subsection does not cite, as the methods promise for the larger themes (#1166), and
// names the studies not cited for the same reason in one marker with the reason once (#1341). A theme whose subsection
// could not be written is named in the overview, so the paper says the section is missing (#1299).
//
// A code with no finding id whose quote is not in the study's text but is in its title is dropped (issue #1199): a title
// is not evidence, and in the Kozak rerun 6f5b2587 four such codes placed studies with no text in themes. A study whose
// codes are all dropped this way is not placed, with TitleOnlyReason, as a study without text. A study with no text at
// all (the extraction's "no text", or no verified finding, no chunk and a blank or placeholder abstract) is not sent to
// the coding: it is placed in no theme with NoTextReason (#1183), since the Kozak reruns reported such studies as bearing
// on no research question, which hid the real cause. Neither reason goes to the second look.
public static partial class ThematicSynthesis
{
    public static string FindingId(int reference, int index) => $"F{reference}.{index + 1}";

    public static IReadOnlyList<(string Id, EvidencedValue Finding)> VerifiedFindings(StudyExtraction? e) =>
        e == null || e.Error != null
            ? Array.Empty<(string, EvidencedValue)>()
            : e.KeyFindings.Select((f, i) => (FindingId(e.ReferenceNumber, i), f))
                .Where(x => x.f.QuoteVerified && !x.f.Value.Equals("not reported", StringComparison.OrdinalIgnoreCase))
                .ToList();

    public static (int Min, int Max) ThemeRange(int studies, int maxThemes)
    {
        if (studies <= 1) return (1, 1);
        int max = Math.Max(2, Math.Min(maxThemes, (int)Math.Ceiling(studies / 3.0)));
        int min = Math.Min(max, Math.Max(2, Math.Min(4, studies / 6)));
        return (min, max);
    }

    public static int ParagraphsFor(int studies) => Math.Clamp((int)Math.Ceiling(studies / 4.0), 1, 8);

    private sealed class CodingAnswer { public List<CodedStudyAnswer>? Studies { get; set; } }
    private sealed class CodedStudyAnswer { public int Ref { get; set; } public List<CodeAnswer>? Codes { get; set; } public string? Reason { get; set; } }
    private sealed class CodeAnswer { public string Label { get; set; } = ""; public List<string>? Findings { get; set; } public string? Quote { get; set; } public List<string>? Questions { get; set; } }

    public static async Task<(List<ThematicCode> Codes, List<UncodedStudy> Uncoded)> CodeStudiesAsync(
        IChatCompletionService chat, string objective, IReadOnlyList<ReferencedPaper> papers,
        IReadOnlyList<StudyExtraction> extractions, int batchSize, int parallelism, Action<int, int>? progress = null, IReadOnlyList<string>? questions = null,
        string criteria = "", SynthesisCache? cache = null, SynthesisReuse? reuse = null)
    {
        questions ??= Array.Empty<string>();
        var byRef = extractions.ToDictionary(e => e.ReferenceNumber);
        var textless = papers.Where(p => HasNoText(p, byRef.GetValueOrDefault(p.ReferenceNumber))).ToList();
        var batches = papers.Except(textless).OrderBy(p => p.ReferenceNumber).Chunk(Math.Max(1, batchSize)).ToList();
        using var throttle = new SemaphoreSlim(Math.Max(1, parallelism));
        int finished = 0;
        var work = batches.Select(async batch =>
        {
            await throttle.WaitAsync();
            try
            {
                var coded = await CodeBatchAsync(chat, objective, batch, byRef, questions, criteria, cache);
                progress?.Invoke(Interlocked.Increment(ref finished), batches.Count);
                return coded;
            }
            finally { throttle.Release(); }
        }).ToList();

        var codes = new List<ThematicCode>();
        var uncoded = textless.Select(p => new UncodedStudy(p.ReferenceNumber, NoTextReason)).ToList();
        foreach (var task in work)
        {
            var (c, u, reused) = await task;
            codes.AddRange(c);
            uncoded.AddRange(u);
            if (reuse != null) { reuse.CodingAnswers++; if (reused) reuse.CodingAnswersReused++; }
        }
        var (secondCodes, stillLeftOut) = await SecondLookAsync(chat, objective, papers, byRef, questions, criteria, cache, batchSize, uncoded, reuse);
        codes.AddRange(secondCodes);
        uncoded = stillLeftOut;
        codes = codes.OrderBy(c => c.Reference).ToList();
        for (int i = 0; i < codes.Count; i++) codes[i].Id = $"C{i + 1}";
        return (codes, uncoded.OrderBy(u => u.Reference).ToList());
    }

    private static string EvidenceText(ReferencedPaper p, StudyExtraction? e)
    {
        var sb = new StringBuilder();
        sb.AppendLine(p.Abstract);
        if (e != null)
            foreach (var f in e.KeyFindings) if (f.QuoteVerified) sb.AppendLine(f.Quote);
        return sb.ToString();
    }

    private static async Task<(List<ThematicCode>, List<UncodedStudy>, bool FromCache)> CodeBatchAsync(
        IChatCompletionService chat, string objective, IReadOnlyList<ReferencedPaper> batch, IReadOnlyDictionary<int, StudyExtraction> byRef,
        IReadOnlyList<string> questions, string criteria, SynthesisCache? cache, string secondLook = "")
    {
        var data = new StringBuilder();
        var allowedFindings = new Dictionary<int, HashSet<string>>();
        foreach (var p in batch)
        {
            byRef.TryGetValue(p.ReferenceNumber, out var e);
            var findings = VerifiedFindings(e);
            allowedFindings[p.ReferenceNumber] = findings.Select(f => f.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            data.AppendLine($"STUDY [{p.ReferenceNumber}] {p.Title}");
            if (e != null && e.Error == null) data.AppendLine($"Study type: {e.StudyType}. Method: {e.Method.Value}");
            if (findings.Count > 0)
                foreach (var (id, f) in findings) data.AppendLine($"{id}{QuestionTag(f)}: {f.Value} (quote: \"{f.Quote}\")");
            else
                data.AppendLine($"No verified findings. Abstract: {(string.IsNullOrWhiteSpace(p.Abstract) ? "(none)" : p.Abstract.Trim())}");
            data.AppendLine();
        }

        var (aim, bearsOn, questionRules, questionField) = CodingQuestionPrompt(objective, questions, criteria);
        string prompt = $$"""
            You are coding studies for the thematic synthesis of a systematic literature review (Thomas & Harden, 2008: line-by-line coding of findings, then descriptive themes).

            {{aim}}
            {{PromptSafety.ReviewerInputNotice}}

            {{PromptSafety.DataOnlyNotice}}

            {{PromptSafety.Wrap(data.ToString(), "the studies to code: verified findings or abstracts")}}

            TASK: For each study, give 1 to 4 codes. A code is a short descriptive label (3 to 8 words) for one thing the study found, proposed or showed that bears on the review objective{{bearsOn}}. Codes should be specific enough that two studies with the same code report the same kind of finding.
            - Base every code on the study's listed findings and name them in "findings" (e.g. ["F3.1"]). Use only finding ids listed for that study.
            - For a study with "No verified findings", base the code on its abstract and copy a verbatim quote (one sentence, max 40 words, unbroken) from the abstract into "quote"; leave "findings" empty.
            - If a study has nothing that bears on the objective{{bearsOn}}, give "codes": [] and a one-sentence "reason".{{questionRules}}{{secondLook}}
            Respond ONLY with a minified JSON object:
            {"studies":[{"ref":3,"codes":[{"label":"...","findings":["F3.1"],"quote":""{{questionField}}}],"reason":""}]}
            """;

        var codes = new List<ThematicCode>();
        var uncoded = new List<UncodedStudy>();
        bool fromCache = false;
        try
        {
            var expected = batch.Select(p => p.ReferenceNumber).ToHashSet();
            string? Validate(CodingAnswer a)
            {
                if (a.Studies == null) return "studies must be a list.";
                var missing = expected.Except(a.Studies.Select(s => s.Ref)).ToList();
                if (missing.Count > 0) return $"every study needs an entry; missing: {string.Join(", ", missing)}.";
                foreach (var s in a.Studies.Where(s => expected.Contains(s.Ref)))
                    foreach (var c in s.Codes ?? new())
                        if ((c.Findings ?? new()).Any(f => !allowedFindings[s.Ref].Contains(f.Trim())))
                            return $"study {s.Ref} uses a finding id that is not listed for it; use only {(allowedFindings[s.Ref].Count == 0 ? "a quote" : string.Join(", ", allowedFindings[s.Ref]))}.";
                return CodeQuestionProblem(a.Studies.Where(s => expected.Contains(s.Ref)).SelectMany(s => (s.Codes ?? new()).Select(c => (s.Ref, c.Questions))), questions);
            }
            (var answer, fromCache) = await CachedAnswerAsync<CodingAnswer>(chat, prompt, PrismaReviewEngine.JsonMode(0.0), Validate, cache, CodingCacheKind, CodingPromptVersion);

            foreach (var p in batch)
            {
                var s = answer.Studies!.First(x => x.Ref == p.ReferenceNumber);
                byRef.TryGetValue(p.ReferenceNumber, out var e);
                var valid = (s.Codes ?? new()).Where(c => !string.IsNullOrWhiteSpace(c.Label)).Take(4).ToList();
                if (valid.Count == 0)
                {
                    uncoded.Add(new UncodedStudy(p.ReferenceNumber, string.IsNullOrWhiteSpace(s.Reason) ? "No code bearing on the objective." : s.Reason.Trim()));
                    continue;
                }
                var evidence = CanonicalText.Of(EvidenceText(p, e));
                int before = codes.Count;
                foreach (var c in valid)
                {
                    var ids = (c.Findings ?? new()).Select(f => f.Trim().ToUpperInvariant()).Distinct().ToList();
                    string quote = (c.Quote ?? "").Trim();
                    string anchor = ids.Count > 0 ? "verified finding"
                        : CitationSupportChecker.QuoteOccursIn(quote, evidence) ? "verified quote" : "unanchored";
                    if (anchor == "unanchored" && QuotesOnlyTitle(quote, p.Title)) continue;
                    codes.Add(new ThematicCode { Reference = p.ReferenceNumber, Label = c.Label.Trim(), FindingIds = ids, Quote = quote, Anchor = anchor, Questions = CodeQuestions(c.Questions, questions), FromCache = fromCache ? true : null });
                }
                if (codes.Count == before) uncoded.Add(new UncodedStudy(p.ReferenceNumber, TitleOnlyReason));
            }
        }
        catch (Exception ex)
        {
            uncoded.AddRange(batch.Select(p => new UncodedStudy(p.ReferenceNumber, $"{CodingFailedReason} ({ex.GetType().Name}).")));
        }
        return (codes, uncoded, fromCache);
    }

    public const string NoTextReason = "It had neither an abstract nor a full text, so nothing could be coded";

    public static bool HasNoText(ReferencedPaper p, StudyExtraction? e) =>
        e?.EvidenceBasis == StudyExtractor.NoText
        || (p.Chunks.Count == 0 && VerifiedFindings(e).Count == 0 && (string.IsNullOrWhiteSpace(p.Abstract) || PlaceholderAbstract.IsPlaceholder(p.Abstract)));

    public const string TitleOnlyReason = "Its codes quoted only its title; it has no abstract or text a code could quote";

    public static bool QuotesOnlyTitle(string quote, string? title) =>
        !string.IsNullOrWhiteSpace(quote) && !string.IsNullOrWhiteSpace(title) && CitationSupportChecker.QuoteOccursIn(quote, title);

    public static SortedSet<int> CitedIn(string? text) =>
        new(CitationSupportChecker.ExtractCitedSentences(text ?? "", "x").SelectMany(s => s.References));

    public static string? RevisionProblem(string before, string after, int referenceCount)
    {
        if (string.IsNullOrWhiteSpace(after)) return "the revision was empty";
        var lost = CitedIn(before).Except(CitedIn(after)).ToList();
        if (lost.Count > 0) return $"the revision dropped the citation of {string.Join(", ", lost.Select(r => $"[{r}]"))}";
        var outOfRange = CitedIn(after).Where(r => r < 1 || r > referenceCount).ToList();
        if (outOfRange.Count > 0) return $"the revision cites numbers outside the reference list: {string.Join(", ", outOfRange)}";
        return ReviewWriter.CitationLoadProblem(after, before) is { } load ? $"the revision breaks the rule on references per sentence ({load})" : null;
    }

    public static string Overview(ThematicCodebook book, int included)
    {
        var sb = new StringBuilder();
        int coded = book.CodedStudies.Count();
        sb.Append($"The findings of the {included} included {(included == 1 ? "study were" : "studies were")} synthesised thematically. ");
        sb.Append($"{(included == 1 ? "The included study" : coded == included ? (included == 2 ? "Both included studies" : $"The {included} included studies") : $"Of these, {coded}")} yielded {book.Codes.Count} {(book.Codes.Count == 1 ? "code" : "codes")}, grouped into {book.Themes.Count} {(book.Themes.Count == 1 ? "theme" : "themes")}: ");
        sb.Append(string.Join("; ", book.Themes.Select(t => $"{t.Name} ({t.Studies.Count} {(t.Studies.Count == 1 ? "study" : "studies")})")));
        sb.Append(". ");
        if (book.Uncoded.Count > 0)
            sb.Append($"{UncodedSubject(book.Uncoded.Count, coded, included)} not placed in a theme{SecondLookClause(book.Uncoded, included)}; the reasons are listed in the evidence map. ");
        var unwritten = book.Themes.Where(t => book.Coverage.Any(c => c.ThemeId == t.Id && c.FillPass == UnwrittenTheme)).ToList();
        if (unwritten.Count > 0)
            sb.Append($"The {(unwritten.Count == 1 ? "subsection" : "subsections")} on {Listed(unwritten.Select(t => $"\"{t.Name}\"").ToList())} could not be written, because the language model's answer failed the checks in code on every try; {(unwritten.Count == 1 ? "its studies are" : "their studies are")} shown in the evidence map only. ");
        sb.Append($"Each {(unwritten.Count == 0 ? "" : "other ")}theme is reported in its own subsection below, and the evidence map shows which studies contribute to which theme.");
        return sb.ToString();
    }

    public const string UnwrittenTheme = "subsection could not be written";

    private static string Listed(IReadOnlyList<string> items) => items.Count == 1 ? items[0] : $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}";

    public static string CoverageSentence(int cited, int included, IReadOnlyList<UncodedStudy> notCited, ThematicCodebook? book = null, string citing = "The synthesis and discussion")
    {
        if (included == 0) return "";
        string s = $"{citing} cite {cited} of the {included} included {(included == 1 ? "study" : "studies")}.";
        if (notCited.Count > 0)
            s += $" Not cited: {string.Join("; ", notCited.GroupBy(n => n.Reason.TrimEnd('.'))
                .Select(g => $"[{string.Join(", ", g.Select(n => n.Reference).OrderBy(r => r))}] {g.Key}"))}.";
        var byTheme = (book?.Coverage ?? new()).Where(c => c.NotCited.Count > 0)
            .Select(c => (Name: book!.Themes.FirstOrDefault(t => t.Id == c.ThemeId)?.Name, c.NotCited, c.Studies.Count)).Where(t => t.Name != null).ToList();
        if (byTheme.Count > 0)
            s += " Coded under a theme but not cited in its subsection: " + string.Join("; ", byTheme.Select(t =>
                $"\"{t.Name}\", {t.NotCited.Count} of its {t.Count}: {string.Join(", ", t.NotCited.OrderBy(r => r).Select(r => $"[{r}]"))}")) + ".";
        return s;
    }

    public static string AnchorSentences(IReadOnlyCollection<ThematicCode> codes)
    {
        int findings = codes.Count(c => c.Anchor == "verified finding"), quotes = codes.Count(c => c.Anchor == "verified quote");
        string s = $"First, the key findings extracted from each study (whose supporting quotes had been found in the paper's text) were coded, and each code names the findings it comes from ({findings} of {codes.Count} {(codes.Count == 1 ? "code" : "codes")}).";
        return quotes == 0 ? s
            : s + $" For studies without verified findings, the code had to quote the abstract verbatim, which was checked in code ({quotes} of {codes.Count} {(codes.Count == 1 ? "code" : "codes")}).";
    }

    public static string MethodsText(ThematicCodebook? book, string? modelName, bool repairEnabled, string? checkModelName = null)
    {
        string model = string.IsNullOrWhiteSpace(modelName) ? "the language model" : $"the language model {MethodsSectionWriter.ModelInBrackets(modelName)}";
        string checkedBy = string.IsNullOrWhiteSpace(checkModelName) || checkModelName == modelName ? "" : $" by a second language model {MethodsSectionWriter.ModelInBrackets(checkModelName)}";
        if (book == null || book.Themes.Count == 0)
        {
            string why = book?.FallbackReason is { Length: > 0 } r ? $" Thematic coding was not used in this run: {r.TrimEnd('.')}." : "";
            return $"The findings were synthesised narratively by {model} from the abstracts and selected full-text passages of the included studies, organised by themes proposed in a preceding outline step.{why} Every cited sentence was then checked against the cited paper{checkedBy} (see the automated citation check).";
        }
        var sb = new StringBuilder();
        sb.Append($"The findings were synthesised thematically, following the thematic synthesis method of Thomas and Harden (2008), with {model} performing each step (descriptive themes only; no analytical themes were developed). ");
        sb.Append(AnchorSentences(book.Codes)).Append(' ');
        sb.Append($"Second, the codes were grouped into {book.Themes.Count} descriptive {(book.Themes.Count == 1 ? "theme" : "themes")}, and a study belongs to a theme when one of its codes does. ");
        sb.Append("The model's answer was rejected until every coded study was either placed in a theme or explicitly left out with a reason. ");
        if (ReuseSentence(book.Reuse) is { Length: > 0 } reused) sb.Append(reused).Append(' ');
        if (book.SecondCoding is { } second)
        {
            sb.Append(second.Kappa is double k
                ? $"A second, independent coding assigned the studies to the same themes; agreement over {second.CellsCompared} study-theme decisions was Cohen's kappa = {k.ToString("0.00", CultureInfo.InvariantCulture)} ({second.Disagreements.Count} disagreement{(second.Disagreements.Count == 1 ? "" : "s")}, listed in thematic-codebook.json). " +
                  Agreement.Sentence(second.Agreements, second.CellsCompared) + Agreement.SameModelSentence("codings")
                : $"A second, independent coding was attempted but could not be completed ({second.Error}). ");
        }
        sb.Append($"Third, each theme was written up as a subsection from its own studies only, with no sentence citing more than {ReviewWriter.MaxReferencesPerSentence} studies. " +
            $"In a theme of up to {ReviewWriter.CiteEveryUpTo} studies every study was to be cited, and studies still uncited were given to one further revision pass. " +
            "A larger theme was synthesised from the studies that report its claims most directly, and its uncited studies are listed with the citation coverage. ");
        sb.Append(repairEnabled
            ? $"Finally, the part of every cited sentence attributed to a paper was checked against that paper{checkedBy}; sentences judged not supported or only partly supported were rewritten once from the paper's evidence and checked again."
            : $"Finally, the part of every cited sentence attributed to a paper was checked against that paper{checkedBy}.");
        return sb.ToString();
    }
}
