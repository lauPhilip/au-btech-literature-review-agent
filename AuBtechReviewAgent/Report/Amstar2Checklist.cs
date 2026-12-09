using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// The AMSTAR 2 table (Shea et al., 2017) for a systematic review's main.tex, the review's honest appraisal of itself,
// written in code from the run's ledger like PrismaChecklist. Each row gives the item, whether it is a critical domain,
// where the paper reports it, and a status (Yes, Partial yes, No, or Not applicable when there is no meta-analysis or
// no study included) with its reason. A status is Yes only when the ledger shows the thing was done as AMSTAR 2 asks;
// where the tool does less (no second person, no registry, no grey literature) it is Partial yes or No, with the
// reason. A reason that could have two causes names the true one: item 4 is No for too few databases, no search table,
// or both. The tool gives no overall confidence rating: AMSTAR 2's authors advise against a score. Item 5 is Partial yes when a person screened the blind sample (#1029) or checked decisions.
//
// AmstarFacts holds what the table needs to know of a run, filled in code from the ledger. Databases counts the
// databases searched, not the look-ups of citation chaining; Appraised counts included studies with an MMAT appraisal
// (a study that is not empirical has none); ScreenedRecords counts the records the model screened, as the flow diagram
// does, and NotScreened the records whose screening call failed, which screened.ris lists as "not screened" (#1144), and FilteredOut the peer-review filter's removals, which it also lists and which carry no model reason (#1306); the table names ("Table A.2") are null when the paper has no such appendix
// table. Item 1 is Yes only when the reviewer framed the question with PICOC or SPIDER and filled every element
// (QuestionFrame, #1026); a frame with an element left out is Partial yes and names it.
public enum AmstarStatus { Yes, PartialYes, No, NotApplicable }

public sealed record AmstarRow(string Item, string Question, bool Critical, string Where, AmstarStatus Status, string Reason);

public sealed record AmstarFacts
{
    public bool HasQuestions { get; init; }
    public bool HasCriteria { get; init; }
    public bool HasProtocol { get; init; }
    public QuestionFrame? Frame { get; init; }
    public int Databases { get; init; }
    public bool ChainingDone { get; init; }
    public int ScreenedRecords { get; init; }
    public int NotScreened { get; init; }
    public int FilteredOut { get; init; }
    public int RecordsWithReason { get; init; }
    public int DualScreened { get; init; }
    public double? ScreeningKappa { get; init; }
    public int HumanReviewed { get; init; }
    public int HumanOverrides { get; init; }
    public string? BlindSample { get; init; }
    public int Included { get; init; }
    public int Extracted { get; init; }
    public int Appraised { get; init; }
    public bool HasCertainty { get; init; }
    public bool FundingDeclared { get; init; }
    public string? SearchTable { get; init; }
    public string? ExtractionTable { get; init; }
    public string? AppraisalTable { get; init; }

    public static AmstarFacts From(ReviewState state, int included, bool hasProtocol, bool hasCertainty, bool fundingDeclared,
        string? searchTable, string? extractionTable, string? appraisalTable)
    {
        var s = state.Stats;
        var searches = state.SearchLogs.Where(l => !SearchStrategyTable.IsChaining(l)).ToList();
        var extractions = state.Extractions.Where(e => e.Error == null).ToList();
        return new()
        {
            HasQuestions = state.ResearchQuestions.Count > 0 || !string.IsNullOrWhiteSpace(state.ReviewObjective),
            HasCriteria = !string.IsNullOrWhiteSpace(state.InclusionCriteria),
            HasProtocol = hasProtocol && !string.IsNullOrWhiteSpace(state.ProtocolSha256),
            Frame = state.Frame,
            Databases = searches.Select(l => l.SourceName).Distinct(StringComparer.Ordinal).Count(),
            ChainingDone = state.SearchLogs.Any(SearchStrategyTable.IsChaining),
            ScreenedRecords = state.Phases.Screening.Count(l => l.Decision != "Error" && l.ExclusionReason != ExclusionReasons.NotPeerReviewed),
            NotScreened = state.Phases.Screening.Count(l => l.Decision == "Error"),
            FilteredOut = state.Phases.Screening.Count(l => l.Decision != "Error" && l.ExclusionReason == ExclusionReasons.NotPeerReviewed),
            RecordsWithReason = state.Phases.Screening.Count(l => l.Decision != "Error" && l.ExclusionReason != ExclusionReasons.NotPeerReviewed && !string.IsNullOrWhiteSpace(l.Reasoning)),
            DualScreened = s.DualScreened,
            ScreeningKappa = s.DualScreened > 0 ? s.ScreeningKappa : null,
            HumanReviewed = AiUseOversight.HumanChecked(state) ? s.HumanReviewed : 0,
            HumanOverrides = AiUseOversight.HumanChecked(state) ? s.HumanOverrides : 0,
            BlindSample = BlindSampleText.Amstar(state.BlindSample),
            Included = included,
            Extracted = extractions.Count,
            Appraised = extractions.Count(e => e.AppraisalCategory != "not_empirical" && e.Appraisal.Count > 0),
            HasCertainty = hasCertainty,
            FundingDeclared = fundingDeclared,
            SearchTable = searchTable, ExtractionTable = extractionTable, AppraisalTable = appraisalTable,
        };
    }
}

public static partial class Amstar2Checklist
{
    public const string Amstar = "Shea, Reeves, Wells, Thuku, Hamel, Moran, Moher, Tugwell, Welch, Kristjansson & Henry (2017), AMSTAR 2: a critical appraisal tool for systematic reviews that include randomised or non-randomised studies of healthcare interventions, or both, BMJ 358, j4008, doi:10.1136/bmj.j4008";
    public const string Robis = "Whiting, Savović, Higgins, Caldwell, Reeves, Shea, Davies, Kleijnen & Churchill (2016), ROBIS: a new tool to assess risk of bias in systematic reviews was developed, Journal of Clinical Epidemiology 69, 225–234, doi:10.1016/j.jclinepi.2015.06.005";

    private const string NoMeta = "no meta-analysis was done; the findings were synthesised in words, as themes";
    private const string NoStudy = "no study was included";

    private static AmstarRow ItemOne(AmstarFacts f, string bothWhere, string criteriaWhere)
    {
        const string Question = "Research questions and inclusion criteria include the PICO components";
        if (!f.HasCriteria || !f.HasQuestions && f.Frame == null)
            return new("1", Question, false, criteriaWhere, AmstarStatus.No,
                f.HasQuestions || f.Frame != null ? "the run holds no inclusion criteria" : f.HasCriteria ? "the run holds no research question" : "the run holds no research question and no inclusion criteria");
        if (f.Frame is not { } frame)
            return new("1", Question, false, bothWhere, AmstarStatus.PartialYes,
                "the questions and the inclusion and exclusion criteria are stated; population, intervention, comparison and outcome are not asked for as separate parts");
        string where = f.HasQuestions ? bothWhere : criteriaWhere;
        string framed = $"the question was framed with {frame.Label} and the inclusion and exclusion criteria are stated";
        return frame.IsComplete
            ? new("1", Question, false, where, AmstarStatus.Yes, framed + $"; every element of {frame.Label} is given")
            : new("1", Question, false, where, AmstarStatus.PartialYes, framed + "; " + frame.MissingSentence());
    }

    private static string AlsoListed(int filtered, int notScreened)
    {
        var parts = new List<string>();
        if (filtered > 0) parts.Add(string.Create(CultureInfo.InvariantCulture, $"the {Records(filtered)} the peer-review filter removed before screening"));
        if (notScreened > 0) parts.Add(string.Create(CultureInfo.InvariantCulture, $"the {Records(notScreened)} that could not be screened, marked as not screened"));
        return parts.Count == 0 ? "" : "; it also lists " + string.Join(" and ", parts);
    }

    private static string Records(int n) => n == 1 ? "1 record" : string.Create(CultureInfo.InvariantCulture, $"{n} records");

    public static IReadOnlyList<AmstarRow> Rows(AmstarFacts f)
    {
        var inv = CultureInfo.InvariantCulture;
        string Where(params string?[] parts) => string.Join("; ", parts.Where(p => !string.IsNullOrEmpty(p)));
        const string Method = " (Methodology)", Decl = " (Declarations)";
        bool studies = f.Included > 0;
        AmstarRow Row(string item, string q, bool critical, string where, AmstarStatus status, string reason) => new(item, q, critical, where, status, reason);
        AmstarRow IfStudies(AmstarRow row) => studies ? row : row with { Status = AmstarStatus.NotApplicable, Reason = NoStudy };
        string dual = f.DualScreened > 0
            ? string.Create(inv, $"a second prompt of the same model screened {f.DualScreened} records{(f.ScreeningKappa is double k ? $" (kappa = {k:0.00})" : "")}, which is not a second reviewer")
            : "no second screening was run";
        string limits = "Limitations of the Review Process (Discussion)";

        return new List<AmstarRow>
        {
            ItemOne(f, Where("Objectives (Introduction)", "Eligibility Criteria" + Method), Where("Eligibility Criteria" + Method)),
            f.HasProtocol
                ? Row("2", "Protocol established before the review, deviations justified", true, Where("Registration and Protocol" + Decl, "protocol.md in the run archive"), AmstarStatus.PartialYes,
                    "protocol.md was written before the search and fingerprinted (SHA-256 on file); it was not registered or published")
                : Row("2", "Protocol established before the review, deviations justified", true, Where("Registration and Protocol" + Decl), AmstarStatus.No, "no protocol was recorded for this run"),
            Row("3", "The choice of study designs is explained", false, Where("Eligibility Criteria" + Method), AmstarStatus.No,
                "the criteria say which studies count, but the paper gives no reason for the designs it chose"),
            f.Databases >= 2 && f.SearchTable != null
                ? Row("4", "Comprehensive literature search strategy", true, Where("Search Execution" + Method, f.SearchTable), AmstarStatus.PartialYes,
                    string.Create(inv, $"{f.Databases} databases were searched with every string and its day on file") + (f.ChainingDone ? ", and the references and citations of the included studies were followed" : "")
                    + "; no study registry, grey literature or expert was consulted, and the cap per source and the years are set by the reviewer without a justification in the paper")
                : Row("4", "Comprehensive literature search strategy", true, Where("Search Execution" + Method, f.SearchTable), AmstarStatus.No,
                    NoSearch(f)),
            Duplicate("5", "Study selection in duplicate", f, dual, limits),
            IfStudies(Row("6", "Data extraction in duplicate", false, Where("Data Collection and Quality Appraisal" + Method), AmstarStatus.No,
                "one model extracted each study once and no person checked the values; the quote rule is a check in code, not a second extractor")),
            f.ScreenedRecords > 0
                ? Row("7", "List of excluded studies with the reason for each exclusion", true, Where("screened.ris in the run archive"), AmstarStatus.PartialYes,
                    string.Create(inv, $"screened.ris lists all {f.ScreenedRecords} screened records with the decision, and {f.RecordsWithReason} carry a reason{AlsoListed(f.FilteredOut, f.NotScreened)}; the studies excluded after the full text are not listed apart from the rest"))
                : Row("7", "List of excluded studies with the reason for each exclusion", true, "", AmstarStatus.No, "no screening decision is on file"),
            !studies ? Row("8", "Included studies described in adequate detail", false, "", AmstarStatus.NotApplicable, NoStudy)
                : f.Extracted > 0
                    ? Row("8", "Included studies described in adequate detail", false, Where("Characteristics of the Included Studies", "Table A.1", f.ExtractionTable), AmstarStatus.PartialYes,
                        "method, sample, study type, key findings and limits of each study are listed with quotes; intervention, comparator and outcome are not extracted as separate items")
                    : Row("8", "Included studies described in adequate detail", false, Where("Table A.1"), AmstarStatus.No, "no data were extracted"),
            !studies ? Row("9", "Satisfactory technique for the risk of bias of each study", true, "", AmstarStatus.NotApplicable, NoStudy)
                : f.Appraised > 0
                    ? Row("9", "Satisfactory technique for the risk of bias of each study", true, Where("Data Collection and Quality Appraisal" + Method, f.AppraisalTable), AmstarStatus.PartialYes,
                        string.Create(inv, $"{f.Appraised} of {f.Included} studies were appraised with MMAT 2018, a general appraisal tool and not a risk of bias tool for each design, applied once by one model with no second appraiser"))
                    : Row("9", "Satisfactory technique for the risk of bias of each study", true, "", AmstarStatus.No, "no study has an MMAT appraisal"),
            IfStudies(Row("10", "Funding of the included studies reported", false, Where("Table A.1", f.ExtractionTable), AmstarStatus.No, "the extraction does not record who funded each study")),
            Row("11", "Appropriate methods for the statistical combination of results", true, Where("What This Review Did Not Assess" + Method), AmstarStatus.NotApplicable, NoMeta),
            Row("12", "Effect of risk of bias on the meta-analysis assessed", false, Where("What This Review Did Not Assess" + Method), AmstarStatus.NotApplicable, NoMeta),
            !studies ? Row("13", "Risk of bias accounted for when interpreting the results", true, "", AmstarStatus.NotApplicable, NoStudy)
                : f.HasCertainty
                    ? Row("13", "Risk of bias accounted for when interpreting the results", true, Where("Certainty of the Evidence" + Method, "Certainty of the Evidence for Each Answer"), AmstarStatus.Yes,
                        "the certainty of each answer is lowered when its studies fail more than half of their MMAT criteria, and it is printed with the answer")
                    : Row("13", "Risk of bias accounted for when interpreting the results", true, "", AmstarStatus.No, "the run rated no answers, so nothing on file shows the appraisal entering the interpretation"),
            IfStudies(Row("14", "Heterogeneity explained and discussed", false, Where("What This Review Did Not Assess" + Method, "Evidence Map of the Thematic Synthesis"), AmstarStatus.No,
                "heterogeneity was not explored; the evidence map and the extraction table show which studies bear on each theme and their designs, but the paper does not analyse why findings differ")),
            Row("15", "Publication bias investigated in a quantitative synthesis", true, Where("What This Review Did Not Assess" + Method), AmstarStatus.NotApplicable,
                "no quantitative synthesis was done, and the risk of bias due to missing results was not assessed at all"),
            f.FundingDeclared
                ? Row("16", "Conflicts of interest and funding of the review reported", false, Where("Support & Funding" + Decl, "Competing Interests" + Decl), AmstarStatus.PartialYes,
                    "the funding of the review is stated; competing interests are left for the authors to declare")
                : Row("16", "Conflicts of interest and funding of the review reported", false, Where("Support & Funding" + Decl, "Competing Interests" + Decl), AmstarStatus.No,
                    "the run recorded no funding statement, and competing interests are left for the authors to declare"),
        };
    }

    internal static string NoSearch(AmstarFacts f)
    {
        string few = f.Databases == 0 ? "no database was searched" : "only 1 database was searched";
        return f.Databases >= 2 ? "no search table was written" : f.SearchTable == null ? few + " and no search table was written" : few;
    }

    private static AmstarRow Duplicate(string item, string question, AmstarFacts f, string dual, string limits)
    {
        string where = "Selection Automation (Methodology); " + limits;
        if (f.BlindSample != null)
            return new(item, question, false, where, AmstarStatus.PartialYes,
                f.BlindSample + (f.HumanReviewed > 0 ? string.Create(CultureInfo.InvariantCulture, $"; a person also checked {f.HumanReviewed} screening decisions and changed {f.HumanOverrides}") : "")
                + $"; {dual}; the other decisions were made by the model alone");
        return f.HumanReviewed > 0
            ? new(item, question, false, where, AmstarStatus.PartialYes,
                string.Create(CultureInfo.InvariantCulture, $"a person checked {f.HumanReviewed} screening decisions and changed {f.HumanOverrides}, and {dual}; the other decisions were made by the model alone"))
            : new(item, question, false, where, AmstarStatus.No, $"the model screened every record and no person checked a decision within the tool; {dual}");
    }

    public static string StatusText(AmstarRow row)
    {
        string label = row.Status switch
        {
            AmstarStatus.Yes => "Yes",
            AmstarStatus.PartialYes => "Partial yes",
            AmstarStatus.No => "No",
            _ => "Not applicable",
        };
        return $"{label}: {row.Reason}";
    }
}
