namespace AuBtechReviewAgent;

// The headings and captions of the systematic review's paper, in one place (#1420), so main.tex, the report page, the
// self-check and the reporting checklists (PRISMA 2020, PRISMA-S, SWiM, RAISE, AMSTAR 2) name every part the same way.
// A checklist points to a part by its heading, followed by the section it sits in, as in "Search execution
// (Methodology)". The page numbers some parts differently, and names the selection part "Selection process"
// (Amstar2Checklist.Page.cs maps one to the other). The LaTeX labels are made from the heading's words in lower case
// (sec:eligibility-criteria), so a change of case keeps every label and anchor. The multivocal paper keeps its own
// headings after Garousi et al. (2019); it shares only the placeholder declarations. IncludedColumns are the six column
// heads of Table A.1, the included studies, on the page and in main.tex (#1449).
public static class ReportHeadings
{
    public const string ResearchQuestions = "Research questions";
    public const string Eligibility = "Eligibility criteria";
    public const string Sources = "Information sources";
    public const string Search = "Search execution";
    public const string Selection = "Selection automation";
    public const string SelectionOnPage = "Selection process";
    public const string DataCollection = "Data collection and quality appraisal";
    public const string SynthesisMethods = "Synthesis methods";
    public const string Swim = "Synthesis reporting to SWiM";
    public const string CitationCheck = "Automated citation check";
    public const string Certainty = "Certainty of the evidence";
    public const string NotAssessed = "What this review did not assess";

    public const string Studies = "Characteristics of the included studies";
    public const string DataDefault = "Data & collection metrics";

    public const string Results = "Results & synthesis";
    public const string Overview = "Overview of the synthesis";
    public const string Answers = "Answers to the research questions";

    public const string Interpretation = "General interpretation";
    public const string EvidenceLimitations = "Limitations of the evidence";
    public const string ReviewLimitations = "Limitations of the review process";
    public const string Implications = "Implications for practice and policy";
    public const string FutureResearch = "Directions for future research";
    public const string HumanReview = "Human screening review";

    public const string Registration = "Registration and protocol";
    public const string Funding = "Support & funding";
    public const string Availability = "Availability of data and code";
    public const string AiUse = "Use of artificial intelligence";
    public const string CompetingInterests = "Competing interests";
    public const string Ethics = "Ethics approval";
    public const string Contributions = "Author contributions";
    public const string AiStatements = "Statements on the use of AI for submission";

    public const string EvidenceMap = "Evidence map of the thematic synthesis";
    public const string CertaintyTable = "Certainty of the evidence for each answer";
    public const string ExtractionTable = "Extracted study data";
    public const string AppraisalTable = "Quality appraisal (MMAT 2018)";
    public const string Years = "Papers per year";
    public const string Platforms = "Platform distribution";
    public const string Venues = "Venue share";
    public const string Diagram = "Grounded architectural synthesis system model diagram";

    public const string IncludedTableOnPage = "Included studies";
    public const string AppraisalOnPage = "Quality appraisal";
    public const string RiskOfBias = "risk of bias";
    public const string CitedBoxes = "Cited boxes in the diagram";
    public const string YearsOnPage = "Included publications per year";
    public const string SourcesOnPage = "Included papers by source";
    public const string VenuesOnPage = "Distribution by publishing venue type";
    public const string TiersOnPage = "Journal quartile and venue tier";

    public static readonly IReadOnlyList<string> IncludedColumns =
        ["Ref.", "Paper Name", "Executive Summary", "Inclusion Rationale", "Source", "Citation (APA 7th)"];
}
