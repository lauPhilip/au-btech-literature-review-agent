namespace AuBtechReviewAgent;

// The headings and captions of the systematic review's paper, in one place (#1420), so main.tex, the report page, the
// self-check and the reporting checklists (PRISMA 2020, PRISMA-S, SWiM, RAISE, AMSTAR 2) name every part the same way.
// A checklist points to a part by its heading, followed by the section it sits in, as in "Search Execution
// (Methodology)". The page numbers some parts differently, and names the selection part "Selection Process"
// (Amstar2Checklist.Page.cs maps one to the other). The LaTeX labels are made from the heading's words in lower case
// (sec:eligibility-criteria), so a change of case keeps every label and anchor. The multivocal paper keeps its own
// headings after Garousi et al. (2019); it shares only the placeholder declarations.
public static class ReportHeadings
{
    public const string ResearchQuestions = "Research Questions";
    public const string Eligibility = "Eligibility Criteria";
    public const string Sources = "Information Sources";
    public const string Search = "Search Execution";
    public const string Selection = "Selection Automation";
    public const string SelectionOnPage = "Selection Process";
    public const string DataCollection = "Data Collection and Quality Appraisal";
    public const string SynthesisMethods = "Synthesis Methods";
    public const string Swim = "Synthesis Reporting to SWiM";
    public const string CitationCheck = "Automated Citation Check";
    public const string Certainty = "Certainty of the Evidence";
    public const string NotAssessed = "What This Review Did Not Assess";

    public const string Studies = "Characteristics of the Included Studies";
    public const string DataDefault = "Data & Collection Metrics";

    public const string Results = "Results & Synthesis";
    public const string Overview = "Overview of the Synthesis";
    public const string Answers = "Answers to the Research Questions";

    public const string Interpretation = "General Interpretation";
    public const string EvidenceLimitations = "Limitations of the Evidence";
    public const string ReviewLimitations = "Limitations of the Review Process";
    public const string Implications = "Implications for Practice and Policy";
    public const string FutureResearch = "Directions for Future Research";
    public const string HumanReview = "Human Screening Review";

    public const string Registration = "Registration and Protocol";
    public const string Funding = "Support & Funding";
    public const string Availability = "Availability of Data and Code";
    public const string AiUse = "Use of Artificial Intelligence";
    public const string CompetingInterests = "Competing Interests";
    public const string Ethics = "Ethics Approval";
    public const string Contributions = "Author Contributions";
    public const string AiStatements = "Statements on the Use of AI for Submission";

    public const string EvidenceMap = "Evidence Map of the Thematic Synthesis";
    public const string CertaintyTable = "Certainty of the Evidence for Each Answer";
    public const string ExtractionTable = "Extracted Study Data";
    public const string AppraisalTable = "Quality Appraisal (MMAT 2018)";
    public const string Years = "Papers per Year";
    public const string Platforms = "Platform Distribution";
    public const string Venues = "Venue Share";
    public const string Diagram = "Grounded Architectural Synthesis System Model Diagram";

    public const string IncludedTableOnPage = "Included Studies";
    public const string AppraisalOnPage = "Quality Appraisal";
    public const string RiskOfBias = "Risk of Bias";
    public const string CitedBoxes = "Cited Boxes in the Diagram";
    public const string YearsOnPage = "Included Publications per Year";
    public const string SourcesOnPage = "Included Papers by Source";
    public const string VenuesOnPage = "Distribution by Publishing Venue Type";
    public const string TiersOnPage = "Journal Quartile and Venue Tier";
}
