using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The multivocal review (Garousi et al., 2019), and the grey literature review as its variant with only the grey pool.
// The Grey Literature Review card is on (G-9, after a run was checked by hand); the Multivocal Literature Review card
// stays "coming soon" until the formal pool is built (block I), because a card that promises academic and grey sources
// must deliver both. The plan is docs/roadmap/mlr-todo.md. Its archive files are the plan with its protocol
// fingerprint, every step's file, the reference enrichment of the formal pool, the report and the model answers the code
// rejected (llm-answers.json.gz, #1367); the raw answers are core files. A lean web run (decision 0026) adds its plan,
// web-search.json, web-pages.json, web-findings.json and web-themes.json.
public sealed class MultivocalModule : IReviewModule
{
    public string Key => "multivocal";
    public string Name => "Multivocal review";
    public string RoutePrefix => "/mlr";

    public IReadOnlyList<string> ArchiveFiles { get; } = new[] { RunHeader.FileName, RunStore.ProtocolFile, MultivocalPlanner.PlanFile, MultivocalSearcher.LedgerFile, MultivocalScreener.ScreeningFile, MultivocalPages.PagesFile, MultivocalQualityAssessor.QualityFile, MultivocalMapper.MapFile, MultivocalExtractor.ExtractionFile, MultivocalSynthesiser.SynthesisFile, MultivocalReporter.ReportFile, GreyReferences.BibFile, GreyReferences.RisFile, GreyReferences.ScreenedFile, ReferenceEnrichmentFile.FileName, ReferenceRealityFile.FileName, MultivocalWriter.PaperFile, MultivocalWriter.AuditFile, MultivocalWriter.OutlineFile, MultivocalWriter.PeerReviewFile, PaperSelfCheckFile.FileName, RunStepFile.FileName, LlmAnswerLog.FileName, WebReviewPlanner.PlanFile, WebSearcher.SearchFile, WebPageReader.PagesFile, WebFinder.FindingsFile, WebThemer.ThemesFile, WebReportWriter.ReportFile, WebReportWriter.AuditFile };

    public IReadOnlyList<ReviewMethod> Cards { get; } = new[]
    {
        new ReviewMethod(
            "multivocal",
            "Multivocal Literature Review",
            "Garousi et al. guidelines",
            "Garousi, Felderer & Mäntylä (2019), Guidelines for including grey literature and conducting multivocal literature reviews, IST 106",
            "https://doi.org/10.1016/j.infsof.2018.09.006",
            "Adds grey literature, such as reports, documentation and practitioner articles, to the academic studies.",
            new[] { "Academic and grey sources", "Quality check for sources that are not peer reviewed", "Every citation checked against the source" },
            Available: false),
        new ReviewMethod(
            "grey",
            "Grey Literature Review",
            "Garousi et al. guidelines",
            "Garousi, Felderer & Mäntylä (2019), Guidelines for including grey literature and conducting multivocal literature reviews, IST 106",
            "https://doi.org/10.1016/j.infsof.2018.09.006",
            "Reviews only grey literature, such as reports, documentation and practitioner articles, where research is scarce.",
            new[] { "Grey sources only", "Quality check for sources that are not peer reviewed", "Every citation checked against the source" },
            Available: true),
    };
}
