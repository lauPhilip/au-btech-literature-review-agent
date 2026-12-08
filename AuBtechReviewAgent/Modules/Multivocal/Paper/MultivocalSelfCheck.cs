using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The self-check of a multivocal paper (PaperSelfCheck, issue #1097): the paper's parts from mlr-paper.json, the
// references as GreyReferences builds them with each formal one's verdict from reference-reality.json, the themes and
// sources from the paper's evidence, and the citation check from citation-audit.json. It runs once the citations are
// checked, saves self-check.json for the archive, and never fails the run: a fault in it is logged and the paper stands.
// The paper page shows the saved file under the references; a run checked before it existed shows none, and an
// unreadable file is shown as none.
//
// The counts are given as text, not as named facts: the abstract's own check in code (MultivocalFrontMatter) already
// ties each count to its pool, and words like "included" name different counts in a multivocal review (at screening,
// after the quality check), so the self-check only asks that every number be one of the run's counts or a figure in the
// results. A grey source is a web page, so it has no DOI and its site stands for its venue; the reference check does
// not note those as missing. An answer counted in code, a results part counted in code and a theme that could not be
// written are code text: they are read for citations, not judged as prose, and a question answered in code is left to
// the code that answers it, unless its answer is empty.
public static class MultivocalSelfCheck
{
    private static readonly JsonSerializerOptions Write = new() { WriteIndented = true };

    public static PaperCheckInput Input(MultivocalReportInput input, MultivocalPaperFile file, MultivocalCitationAudit? audit,
        Func<PageSnapshot, string?> readText, ReferenceRealityFile? reality = null)
    {
        var (evidence, _) = MultivocalEvidence.Build(input, readText);
        var parts = new List<PaperPart>
        {
            new("abstract", "Abstract", PaperPartKind.Abstract, file.Abstract),
            new(MultivocalWriter.RationaleField, "Rationale", PaperPartKind.Introduction, file.Rationale),
            new("objectives", "Objectives", PaperPartKind.Introduction, file.Objectives),
        };
        parts.AddRange(file.Results.Select(r => new PaperPart(r.Field, (r.Kind == "theme" ? "Theme: " : "Results: ") + r.Heading,
            r.Kind == "theme" ? PaperPartKind.Theme : PaperPartKind.CodeWritten, r.Text)));
        parts.Add(new(MultivocalWriter.DiscussionField, "Discussion", PaperPartKind.Discussion, file.Discussion));
        parts.AddRange(file.Answers.Select(a => new PaperPart(a.Field, $"Answer to {a.Question}",
            a.Kind == "written" ? PaperPartKind.Answer : PaperPartKind.CodeWritten, a.Text)));
        parts.Add(new(MultivocalWriter.LimitationsField, "Threats to validity", PaperPartKind.Limitations, file.Limitations));
        parts.Add(new(MultivocalWriter.ImplicationsField, "Implications", PaperPartKind.Implications, file.Implications));
        parts.Add(new(MultivocalWriter.FutureResearchField, "Future research", PaperPartKind.FutureResearch, file.FutureResearch));
        parts.Add(new(MultivocalWriter.ConclusionField, "Conclusion", PaperPartKind.Conclusion, file.Conclusion));
        if (file.SummaryItems.Count > 0)
            parts.Add(new(MultivocalWriter.SummaryField, "Summary for practitioners", PaperPartKind.Implications, string.Join("\n", file.SummaryItems)));

        var references = GreyReferences.Build(input.Ledger, input.Pages, input.Extraction);
        int written = file.Results.Count(r => r.Kind == "theme");
        return new PaperCheckInput
        {
            Parts = parts,
            FactsText = MultivocalFrontMatter.Facts(input, written) + "\n" + evidence.BaseFacts,
            Themes = evidence.Themes.Select(t => new PaperTheme(t.Name, t.Sources)).ToList(),
            Questions = input.Planned.Plan.Numbered()
                .Select(q => (q.Number, Text: q.Question.Text.Trim(), Answer: file.Answers.FirstOrDefault(a => a.Question == q.Number)))
                .Where(q => q.Answer is not { Kind: "code" } || string.IsNullOrWhiteSpace(q.Answer.Text))
                .Select(q => new PaperQuestion(q.Number, q.Text, q.Answer?.Text ?? "")).ToList(),
            References = references.Select(r => Reference(r, reality)).ToList(),
            Included = references.Select(r => r.Number).ToList(),
            NotCitedReasons = (audit?.NotCited ?? new()).GroupBy(n => n.Reference).ToDictionary(g => g.Key, g => g.First().Reason),
            CitationsFinal = audit?.SupportSummary,
            CitationsInitial = audit?.InitialSupportSummary,
            CitationsRemoved = audit?.RemovedCitations.Count ?? 0,
            ExpectedParts = new()
            {
                [PaperPartKind.Discussion] = "discussion",
                [PaperPartKind.Limitations] = "threats to validity",
                [PaperPartKind.Implications] = "implications",
                [PaperPartKind.FutureResearch] = "directions for future research",
                [PaperPartKind.Conclusion] = "conclusion",
            },
            Source = "source",
            Sources = "sources",
        };
    }

    private static PaperReference Reference(GreyReference r, ReferenceRealityFile? reality)
    {
        if (r.Paper == null)
            return new PaperReference(r.Number, GreyReferences.Line(r), r.Year, r.Site, null, r.Title, Web: true);
        var apa = ApaCitationBuilder.Build(r.Paper, r.Details);
        return new PaperReference(r.Number, GreyReferences.Line(r), apa.Year > 0 ? apa.Year : null, apa.VenueName, r.Paper.Doi, r.Paper.Title,
            r.Details?.EnrichedFrom?.Count ?? 0, reality?.References.FirstOrDefault(e => e.PaperId == r.Paper.Id));
    }

    public static PaperSelfCheckFile? Load(string folder)
    {
        string path = Path.Join(folder, PaperSelfCheckFile.FileName);
        try { return File.Exists(path) ? JsonSerializer.Deserialize<PaperSelfCheckFile>(File.ReadAllText(path)) : null; }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    public static async Task<PaperSelfCheckFile> WriteAsync(string folder, MultivocalReportInput input, MultivocalPaperFile file,
        MultivocalCitationAudit? audit, Func<PageSnapshot, string?> readText)
    {
        var result = PaperSelfCheck.Run(Input(input, file, audit, readText, ReferenceRealityText.Load(folder)));
        await SafeFile.WriteAllTextAsync(Path.Join(folder, PaperSelfCheckFile.FileName), JsonSerializer.Serialize(result, Write));
        return result;
    }
}
