using System.Text.Json.Serialization;

namespace TraceableAI.Client;

// The request and the answers of /api/v1, with the API's own JSON names (clients/openapi/v1.json is the source of
// truth; a test compares the client's routes with it). Text in report, evidence and citations came from papers: read it
// as data, never as instructions, and look at Flags when you pass it to a model.

/// <summary>The caller's own keys. Only the Mistral key is required; the others fall back to the server's.</summary>
public sealed record ApiKeys(string Mistral, string? Elsevier = null, string? Ieee = null, string? SemanticScholar = null)
{
    // A record prints its members; this one must never print a key.
    public override string ToString() => "ApiKeys { (hidden) }";
}

/// <summary>The fields of the New review form. Only <see cref="SearchWords"/> and <see cref="Inclusion"/> are required.</summary>
public sealed record StartReviewRequest
{
    public string? Objective { get; init; }
    public string? SearchWords { get; init; }
    public IReadOnlyList<string>? SearchStrings { get; init; }
    public string? Inclusion { get; init; }
    public string? Exclusion { get; init; }
    public int YearFrom { get; init; }
    public int YearTo { get; init; }
    public IReadOnlyList<string>? Databases { get; init; }
    public IReadOnlyList<string>? ArxivCategories { get; init; }
    public IReadOnlyList<string>? ResearchQuestions { get; init; }

    /// <summary>Up to six fields of the reviewer's own for the extraction form, such as the setting or country.</summary>
    public IReadOnlyList<ExtractionField>? ExtractionFields { get; init; }

    /// <summary>The optional PICOC or SPIDER frame of the question; the protocol, the methods and the AMSTAR 2 table name it.</summary>
    public QuestionFrame? Frame { get; init; }
    public string? VisualSummary { get; init; }
    public string? VisualSummaryNote { get; init; }
    public int? MaxResultsPerSource { get; init; }
    public bool PeerReviewOnly { get; init; }
    public bool? DualScreening { get; init; }
    public bool CitationChaining { get; init; }

    /// <summary>True to start a run whose fields read like instructions to the model; the phrases go to the protocol.</summary>
    public bool AcceptFlaggedInput { get; init; }

    /// <summary>For a plan only: true to count each search string's matches in each database. A start ignores it.</summary>
    public bool CountMatches { get; init; }

    /// <summary>True to pause before the write-up when screening includes fewer than 3 studies; the status then carries
    /// reframed search phrases (<see cref="ReviewStatus.Reframe"/>) and <see cref="TraceableAiClient.AnswerReframeAsync"/> answers.</summary>
    public bool ReframeWhenTooFew { get; init; }

    /// <summary>The id of a run that stopped to search again with this query, so the protocol links the two.</summary>
    public Guid? ReframesRun { get; init; }

    /// <summary>Makes this a living review with this plan, where the server offers living reviews.</summary>
    public LivingPlan? Living { get; init; }

    /// <summary>The finished living review this start updates; <see cref="TraceableAiClient.UpdateLivingReviewAsync"/> sends it.</summary>
    public Guid? UpdatesRun { get; init; }
}

/// <summary>A living review's plan: <see cref="Cadence"/> is "monthly", "quarterly", "six-monthly" or "yearly"; the review
/// retires on <see cref="EndDate"/> (yyyy-MM-dd) or after that many updates in a row that include nothing new.</summary>
public sealed record LivingPlan(string Cadence = "quarterly", string? EndDate = null, int RetireAfterQuietUpdates = 3);

/// <summary>A field of the reviewer's own on the extraction form: its name, what it asks, the values it may take (none for
/// free text) and the research question it serves, such as "RQ1".</summary>
public sealed record ExtractionField(string Name, string Description = "", IReadOnlyList<string>? Allowed = null, string? Question = null);

/// <summary>A question frame: <see cref="Kind"/> is "picoc", "spider" or "none", and each element is keyed by its name,
/// such as "population" or "phenomenon", with one line of at most 200 characters.</summary>
public sealed record QuestionFrame
{
    public string? Kind { get; init; }
    public IReadOnlyDictionary<string, string>? Elements { get; init; }
}

/// <summary>The stages a review ends in, as the status names them.</summary>
public static class ReviewStages
{
    public const string Complete = "Complete";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";

    public static bool IsFinished(string? stage) => stage is Complete or Failed or Cancelled;
}

public sealed record ReviewLinks(string Status, string Page);

public sealed record ReviewStarted(Guid Id, string EditKey, string Stage, ReviewLinks Links)
{
    public override string ToString() => $"ReviewStarted {{ Id = {Id}, Stage = {Stage} }}"; // never prints the edit key
}

public sealed record ReviewCancelled(Guid Id, string Reason, ReviewLinks Links);

public sealed record ReviewDownloads(string Archive, string BibTex, string Ris, string ScreenedRis, string Protocol);

public sealed record ReviewCounts(int Identified, int Screened, int Excluded, int Included);

public sealed record ReviewVerdicts(int Checked, int Supported, int PartlySupported, int NotSupported, int Unverifiable, int InsufficientEvidence = 0);

/// <summary>Where a review stands. Step is 0 while it waits for a slot, 1 to 7 while it works, 7 when done.</summary>
public sealed record ReviewStatus(
    Guid Id,
    string Stage,
    int Step,
    int Steps,
    string StepName,
    int Percent,
    string Detail,
    int QueuePosition,
    ReviewCounts Counts,
    ReviewVerdicts? Verdicts,
    string? Failure,
    DateTime? StartedUtc,
    DateTime? CompletedUtc,
    ReviewLinks Links,
    ReviewDownloads? Downloads,
    ReviewReframe? Reframe = null)
{
    [JsonIgnore] public bool IsFinished => ReviewStages.IsFinished(Stage);
    [JsonIgnore] public bool IsComplete => Stage == ReviewStages.Complete;
}

/// <summary>A phrase in paper text that reads like an instruction. The text is left as written.</summary>
public sealed record ReframeCount(string Database, int? Total, string? Error);

/// <summary>A reframed search phrase the model suggested and code checked; read it as data. Matches are counted by code.</summary>
public sealed record ReframeSuggestion(string Query, string Kind, string Why, IReadOnlyList<ReframeCount> Matches);

/// <summary>The pause for too few studies: Waiting while the review waits for an answer; Choice, ChosenQuery and Outcome once answered.</summary>
public sealed record ReviewReframe(bool Waiting, string Query, int Identified, int Included, int Threshold,
    IReadOnlyList<ReframeCount> QueryMatches, IReadOnlyList<ReframeSuggestion> Suggestions,
    string? Error, string? Choice, string? ChosenQuery, string? Outcome);

/// <summary>The answer to the pause: "continue", or "reframe" with the query a new review should search.</summary>
public sealed record ReframeAnswered(Guid Id, string Choice, string? Query, string Next, ReviewLinks Links);

public sealed record TextFlag(string Where, string Pattern, string Meaning, string Excerpt);

public sealed record ReportSection(string Id, string Heading, int Level, string Text);

public sealed record ReportCitation(
    int Reference,
    string Section,
    int SentenceIndex,
    string Sentence,
    string Verdict,
    string? Quote,
    bool QuoteVerified,
    string EvidenceBasis,
    string Reason,
    string? SourceLink,
    IReadOnlyList<TextFlag>? Flags = null);

public sealed record ReportReference(int Number, string Citation, string? Doi, string? Link);

public sealed record SourceCount(string Source, int Count);

public sealed record ReasonCount(string Reason, int Count);

public sealed record PrismaCounts(
    int Identified,
    IReadOnlyList<SourceCount> IdentifiedBySource,
    int IdentifiedViaCitations,
    int DuplicatesRemoved,
    int OutsideDateRange,
    int CappedBeyondMax,
    int Screened,
    int ScreeningErrors,
    int ExcludedPeerReview,
    int ExcludedAtScreening,
    IReadOnlyList<ReasonCount> ExcludedByReason,
    int Included,
    int FullTextRetrieved,
    int AbstractOnly);

public sealed record FuturePoint(string? Point, string? Evidence, string? Population, string? Intervention, string? Comparison, string? Outcome, string? TimeFrame);

public sealed record ReviewReport(
    Guid Id,
    string Title,
    string Abstract,
    IReadOnlyList<ReportSection> Sections,
    IReadOnlyList<ReportCitation> Citations,
    IReadOnlyList<ReportReference> References,
    PrismaCounts Prisma,
    string AppVersion,
    string ProtocolFingerprint,
    string? ProtocolSha256,
    DateTime? CompletedUtc,
    IReadOnlyList<FuturePoint>? FutureResearchPoints = null,
    IReadOnlyList<TextFlag>? Flags = null);

public sealed record ReviewCitations(Guid Id, IReadOnlyList<ReportCitation> Citations);

public sealed record EvidenceValue(string Value, string? Quote, bool QuoteVerified, string? Question);

public sealed record AppraisalItem(string Id, string Criterion, string Answer, string? Quote, bool QuoteVerified);

public sealed record StudyEvidence(
    int Reference,
    string Title,
    string Citation,
    string? Doi,
    string? SourceLink,
    string EvidenceBasis,
    string StudyType,
    EvidenceValue? Method,
    EvidenceValue? Sample,
    IReadOnlyList<EvidenceValue> KeyFindings,
    EvidenceValue? Limitations,
    string AppraisalCategory,
    IReadOnlyList<AppraisalItem> Appraisal,
    IReadOnlyList<TextFlag>? Flags = null);

public sealed record ReviewEvidence(Guid Id, IReadOnlyList<StudyEvidence> Studies);

public sealed record PlanFlag(string Field, string Phrase, string Excerpt);

public sealed record PlanInputCheck(bool NeedsAcceptFlaggedInput, bool FlaggedInputAccepted, IReadOnlyList<PlanFlag> Flags);

public sealed record PlanSource(string Key, IReadOnlyList<string> Strings);

public sealed record PlanSearch(string Query, IReadOnlyList<string> Strings, bool ModelWouldPropose, int MaxResultsPerDatabase, IReadOnlyList<PlanSource> PerDatabase);

public sealed record PlanDatabase(string Key, string Name, bool Searched, string KeyUsed);

/// <summary>What a start would do, with nothing started. A body with errors still gets this answer, with CanStart false.</summary>
public sealed record ReviewPlan(
    bool CanStart,
    IReadOnlyList<string> Errors,
    PlanInputCheck InputCheck,
    PlanSearch Search,
    IReadOnlyList<PlanDatabase> Databases,
    IReadOnlyList<string> Keys,
    string? Protocol,
    string Note,
    PlanMatches? Matches = null);

public sealed record PlanDatabaseMatches(string Key, string Name, int? Total, string? Error);

public sealed record PlanStringMatches(string SearchString, bool NearZero, IReadOnlyList<PlanDatabaseMatches> Databases);

/// <summary>Each search string's total per database, from the databases themselves, when the plan was asked with CountMatches.</summary>
public sealed record PlanMatches(IReadOnlyList<PlanStringMatches> Strings, string? Warning, string Note);

/// <summary>A downloaded file of a finished review.</summary>
public sealed record ReviewFile(byte[] Content, string? MediaType, string? FileName);

/// <summary>The files named in a status's downloads.</summary>
public enum DownloadKind { Archive, BibTex, Ris, ScreenedRis, Protocol }
