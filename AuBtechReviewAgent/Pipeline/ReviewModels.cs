using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The records a systematic run reads and writes: the papers the sources return, the rows of the included studies, the
// screening log, the search log, the reviewer's request and the records removed before screening. All of them are
// serialised into the ledger (transparent-process.json), and ReviewRequest is also the body of the API's run request,
// so no name here may change.
//
// AcademicPaper carries the bare DOI ("10.1016/j.epsr.2025.109876") when the source returns one, a landing-page URL for
// when there is none, a direct link to a legal open-access PDF when the source knows one, and the times cited as the
// source counted them on the day of the search (null when it gives none), and the language the source's metadata names as
// a lower-case ISO 639-1 code (RecordLanguage; null when it names none, and then left out of every file). In IncludedPaperMetricRow, ReferenceNumber is
// the 1-based place in the run's reference list that the [n] markers, the extraction table and the LaTeX bibliography
// all use; IntegrityNote is a correction, an expression of concern or a published version for Table A.1, and
// SummaryNote says what code left out of the summary because the full text did not support it. Origin is the screening
// log's origin when the record came from citation chaining, and left out for a database search (#1163).
//
// A ScreeningLog's venue, year, authors and DOI come straight from the source API, not from the model, so the citation
// and the quartile lookup can be traced to what the database returned. When a human reviewer changes a decision, the
// model's is kept in ModelDecision. The second screening prompt's answer is kept beside the first (dual screening), with
// the model's confidence (high, medium or low), and ThirdDecision and ThirdReasoning hold the third reading that settled a
// disagreement of the two (#1138). Uncertain marks a decision for human attention first: the screenings
// disagreed, confidence was low, or the paper's text held instruction-like phrases. Origin is "database search" or
// "citation chaining", ExclusionReason the group of reasons for PRISMA item 16a (ExclusionReasons), CriteriaParts each
// part of the inclusion criterion as each screener judged it (#564), and RecordSubject and OnSubject what the record is
// about and whether that is the subject of the research questions (#962). In a rapid run, SecondReason says why a record was
// screened a second time and AuditSample that it was in the audit sample (TargetedSecondScreening); both are left out of
// every other run's ledger. A PlatformSearchLog names the search-string
// phrasing used, the file with the source's raw answer and its SHA-256, whether the response came from the cache, and TotalHits, the
// matches the database said it had for the string, when its answer named them (#1027).
//
// In ReviewRequest, DualScreening screens every record twice with two independent prompts, CitationChaining adds the
// references and citing papers of the included studies (OpenAlex), and ArtifactKind is what to build from the findings.
// SearchStrings are the extra strings the reviewer approved before the run: null lets the model propose them, an empty
// list searches the primary query only. Method is the kind of review (only available ones run), ResearchQuestions are
// answered one by one in the conclusion (at most ReviewInputGuard.MaxResearchQuestions), and ArxivCategories limits the
// arXiv search (null or empty: every field of arXiv). Frame is the optional PICOC or SPIDER frame of the question
// (QuestionFrame, #1026); null keeps a run exactly as before. YearReason is the reviewer's one-line reason for the year
// range, which a rapid review requires and keeps in its protocol (RapidProfile, #1430); other runs leave it null. Audience
// is who a rapid overview is for, in the reviewer's words (optional, PRISMA-RR item 3, #1460); other runs leave it null. Living
// is a living review's plan, its cadence and when it retires (LivingProfile, decision 0029); other runs leave it null.
// UpdatesEarlierVersion marks a living update, whose plan is the earlier version's (LivingUpdate.RequestFor, #1493).
public record AcademicPaper(
    string Id, 
    string Title, 
    string Abstract, 
    string PublishedDate, 
    List<string> Authors,
    string JournalSource,
    string? Doi = null,
    string? Url = null,
    string? PdfUrl = null,
    int? CitedByCount = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Language = null
);

public class IncludedPaperMetricRow
{
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string ApaCitation { get; set; } = string.Empty;
    public string SourcePlatform { get; set; } = string.Empty;
    public int Year { get; set; } = 2026;
    public string VenueType { get; set; } = "Other";
    public string InclusionRationale { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Quartile { get; set; } = "N/A";
    public string ConferenceRating { get; set; } = "N/A";

    public int ReferenceNumber { get; set; }

    public string PaperId { get; set; } = string.Empty;
    public List<string> Authors { get; set; } = new();
    public string VenueName { get; set; } = string.Empty;
    public string? Doi { get; set; }
    public string? Url { get; set; }

    public ReferenceDetails? Details { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IntegrityNote { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SummaryNote { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Origin { get; set; }
}

public record ScreeningLog(
    string PaperId, 
    string Title, 
    string Decision, 
    string Reasoning, 
    string ApaCitation, 
    string BriefSummary,
    string VenueType = "",
    string VenueName = "",
    int Year = 0,
    List<string>? Authors = null,
    string? Doi = null,
    string? Url = null,
    string? Abstract = null,
    string? ModelDecision = null,
    bool HumanReviewed = false,
    string? HumanNote = null,
    string? SecondDecision = null,
    string? SecondReasoning = null,
    string? Confidence = null,
    bool Uncertain = false,
    List<string>? InjectionFlags = null,
    bool FromCache = false,
    string Origin = "database search",
    string? ExclusionReason = null,
    int? CitedByCount = null,
    ReferenceDetails? Details = null,
    List<CriterionCheck>? CriteriaParts = null,
    List<CriterionCheck>? SecondCriteriaParts = null,
    string? RecordSubject = null,
    string? OnSubject = null,
    string? SecondRecordSubject = null,
    string? SecondOnSubject = null,
    string? ThirdDecision = null,
    string? ThirdReasoning = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SecondReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? AuditSample = null
);

public class PlatformSearchLog
{
    public string SourceName { get; set; } = string.Empty;
    public string Timestamp { get; set; } = string.Empty;
    public string TargetUrl { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int PapersFound { get; set; }
    public string ErrorMessage { get; set; } = "None";
    public string QueryUsed { get; set; } = string.Empty;
    public string? RawResponseFile { get; set; }
    public string? RawResponseSha256 { get; set; }
    public bool FromCache { get; set; }
    public bool YearsSent { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? TotalHits { get; set; }
}

public record ReviewRequest(
    string Query,
    string Objective,
    string Inclusion,
    string Exclusion,
    int MaxResultsPerSource,
    bool PeerReviewOnly = false,
    string SynthesisDirective = "",
    UserApiKeys? UserKeys = null,
    IReadOnlyCollection<string>? SelectedSources = null,
    int YearFrom = 0,
    int YearTo = 0,
    bool HumanScreeningReview = false,
    bool DualScreening = true,
    bool CitationChaining = false,
    string ArtifactKind = ArtifactKinds.ConceptMap,
    IReadOnlyList<string>? SearchStrings = null,
    string Method = "systematic",
    IReadOnlyList<string>? ResearchQuestions = null,
    IReadOnlyList<string>? ArxivCategories = null,
    IReadOnlyList<ExtractionField>? ExtractionFields = null,
    QuestionFrame? Frame = null,
    bool BlindScreeningSample = false,
    bool ReframeWhenTooFew = false,
    Guid? ReframesRun = null,
    string? YearReason = null,
    LivingPlan? Living = null,
    string? Audience = null,
    bool UpdatesEarlierVersion = false
);

public record RemovedRecord(
    string PaperId,
    string Title,
    string Source,
    string QueryUsed,
    int Year,
    string Reason,
    string? DuplicateOf = null,
    string? Doi = null)
{
    public const string Duplicate = "Duplicate";
    public const string OutsideYearRange = "Outside year range";
    public const string OverCap = "Over per-source cap";
    public const string OtherLanguage = "Not in English";
    public const string ScreenedEarlier = "Screened in an earlier version";
}
