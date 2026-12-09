using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The systematic review (PRISMA 2020), and its rapid and living variants. The rapid card's fixed rules are in
// RapidProfile (decision 0021) and the living card's plan in LivingProfile (decision 0029); both stay off until a real
// run has been read. The module's runs are done by PrismaReviewEngine; the
// PRISMA-only files move into this folder step by step. It lists the ledger and audit files of a systematic review in
// the order they appear in the archive.
public sealed class SystematicModule : IReviewModule
{
    public string Key => ReviewMethod.SystematicKey;
    public string Name => "Systematic review";
    public string RoutePrefix => "/review";

    public IReadOnlyList<string> ArchiveFiles { get; } = new[]
    {
        RunHeader.FileName, RunStore.ProtocolFile, "transparent-process.json", "prisma-report.json", "llm-calls.json", "extraction.json",
        "citation-audit.json", ArtifactLinks.FileName, RunStore.NotesFile, ReportEditLog.FileName, "thematic-codebook.json", "run-metrics.json", "peer-review-feedback.json",
        "stylistic-transformation-ledger.json", "grounded-outline.txt", ReferenceEnrichmentFile.FileName, PaperSelfCheckFile.FileName,
        RetractionCheckFile.FileName, ReferenceRealityFile.FileName, TikzDiagram.FileName, RunStepFile.FileName, RunTimeline.FileName, PriorReviewFile.FileName,
        LlmAnswerLog.FileName,
        ReframeFile.FileName, LivingChain.FileName,
    };

    public IReadOnlyList<ReviewMethod> Cards { get; } = new[]
    {
        new ReviewMethod(
            ReviewMethod.SystematicKey,
            "Systematic Literature Review",
            "PRISMA 2020",
            "Page et al. (2021), The PRISMA 2020 statement, BMJ 372:n71",
            "https://www.prisma-statement.org/prisma-2020",
            "Answers a focused question from peer-reviewed studies, by a plan written before the search.",
            new[] { "Protocol written first", "Two independent screenings", "Quality appraisal (MMAT)", "Every citation checked against the paper" },
            Available: true),
        new ReviewMethod(
            "rapid",
            "Rapid Review",
            "Cochrane rapid review guidance",
            "Garritty et al. (2024), Updated recommendations for the Cochrane rapid review methods guidance for rapid reviews of effectiveness, BMJ 384:e076335",
            "https://doi.org/10.1136/bmj-2023-076335",
            "A fast overview of a topic in a short brief. It searches less widely, never checks less, and states every shortcut.",
            new[] { "Protocol written first", "Two databases or more, a set year range", "A second screening of includes, unsure records and a 20% sample", "Every citation checked against the paper" },
            Available: false),
        new ReviewMethod(
            "living",
            "Living Systematic Review",
            "PRISMA 2020, kept up to date",
            "Elliott et al. (2017), Living systematic review: 1. Introduction, the why, what, when, and how, Journal of Clinical Epidemiology 91",
            "https://doi.org/10.1016/j.jclinepi.2017.08.010",
            "A systematic review you keep up to date. Each update searches again, decides only the new records and says what changed.",
            new[] { "Update plan in the protocol", "Each version dated, with what changed", "Every citation checked against the paper" },
            Available: false),
    };
}
