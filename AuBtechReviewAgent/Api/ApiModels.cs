using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The request and answer types of the REST API. Their type and property names are the API's contract
// (clients/openapi/v1.json) and must not change. ReviewCounts.Screened is what the screener judged, as the paper counts
// it: the records the peer-reviewed-only filter removed are a removal before screening, in neither screened nor
// excluded, so screened = excluded + included once screening is done (#1264).
//
// StartReviewBody is the body of POST /api/v1/reviews: the fields of the New review form. SearchWords (the primary query)
// and Inclusion are required; the Objective is optional, as on the form. Up to four extra SearchStrings may be given;
// left out, the model proposes them during the run. Years of 0 mean no limit. Databases are SourceCatalog keys; left
// out, every database the caller's keys can reach is searched. Up to eight ArxivCategories, such as cs.SE, limit the
// arXiv search. Up to four ResearchQuestions are answered one by one in the conclusion. Up to six ExtractionFields add
// the reviewer's own fields to the extraction form (#1028): a name, a description, optional allowed values and the
// research question each serves. Frame is the optional PICOC or SPIDER frame of the question (#1026): Kind "picoc",
// "spider" or "none", and Elements from an element key such as "population" or "phenomenon" to one line of at most 200
// characters. VisualSummary is an ArtifactKinds
// key such as "concept-map", "table" or "none", and VisualSummaryNote says what it should show. MaxResultsPerSource is
// 1 to 50 (default 5). The form asks once before a run whose fields contain instruction-like phrases; through the API the
// caller confirms with AcceptFlaggedInput, and the phrases are then written to the protocol. CountMatches is read only by
// the plan: it asks each database for the matches of each search string before a start (#1385); a start ignores it.
// ReframeWhenTooFew opts in to the pause the form always asks for (#1384): when screening includes fewer than
// TopicReframe.MinIncluded studies the run waits before the write-up, its status carries the reframe suggestions, and
// POST /reviews/{id}/reframe answers. ReframesRun names the run that stopped to search again with this query; it must be
// a systematic run on this server whose reframe.json records that choice, and the protocol then links the two runs.
// Living starts a living review with its plan, and UpdatesRun updates one with that run's edit key (ReviewApi.Living).
//
// ApiCallerKeys are the caller's own keys from the request headers; they live only as long as the run that uses them,
// and ToString never prints a key. Model is the model key, for Provider (Mistral when empty, #1366),
// and ToString never prints a key, in a log line or anywhere else. DevToken is the developer token of X-Dev-Token
// (issue #1135), kept the same way: it is only compared with the server's token and never printed. An ApiResult is a value or an ApiProblem: what went
// wrong in plain English, with its HTTP status, sent as RFC 9457 problem details. A cancelled run ends in the stage
// "Cancelled" at its next safe point; its status shows when. ReviewLinks always exist for a run; ReviewDownloads only
// once it is finished. ReviewVerdicts are the citation checks as on the run's summary card; InsufficientEvidence is the
// abstract-only verdict, so the five add up to Checked (#1281). ReviewStatus.Step counts the
// seven steps the run view shows (ReviewSteps): 0 while the run waits for a slot, 1 to 7 while it works, 7 when it is done.
// ApiReframe is the pause for too few studies (#1384) as the status shows it, from the run's reframe.json, and null when
// the run never paused. Waiting is true while the run waits for POST /reviews/{id}/reframe. The suggestions are the
// model's text, checked in code; their match counts were read by code from each database's own total, and a count that
// failed has its error. Choice ("continue" or "reframe"), ChosenQuery and Outcome are set once the pause is answered or
// timed out. ReframeAnswerBody answers it: Continue goes on with the studies found; a Query stops the run as cancelled so
// a new run can search with it (searchWords, with this run's id as reframesRun). Exactly one of the two.
public sealed class StartReviewBody
{
    public string? Objective { get; init; }

    public string? SearchWords { get; init; }

    public List<string>? SearchStrings { get; init; }

    public string? Inclusion { get; init; }

    public string? Exclusion { get; init; }

    public int YearFrom { get; init; }
    public int YearTo { get; init; }

    public List<string>? Databases { get; init; }

    public List<string>? ArxivCategories { get; init; }

    public List<string>? ResearchQuestions { get; init; }

    public List<ExtractionField>? ExtractionFields { get; init; }

    public QuestionFrameBody? Frame { get; init; }

    public string? VisualSummary { get; init; }

    public string? VisualSummaryNote { get; init; }

    public int? MaxResultsPerSource { get; init; }

    public bool PeerReviewOnly { get; init; }
    public bool? DualScreening { get; init; }
    public bool CitationChaining { get; init; }

    public bool AcceptFlaggedInput { get; init; }

    public bool CountMatches { get; init; }

    public bool ReframeWhenTooFew { get; init; }

    public Guid? ReframesRun { get; init; }

    public LivingPlan? Living { get; init; }

    public Guid? UpdatesRun { get; init; }
}

public sealed class QuestionFrameBody
{
    public string? Kind { get; init; }

    public Dictionary<string, string>? Elements { get; init; }
}

public sealed record ApiCallerKeys(string Model, string Elsevier = "", string Ieee = "", string Scholar = "", string DevToken = "", string Provider = "")
{
    public UserApiKeys ToUserKeys(bool developer = false) => new(Model,
        Elsevier.Length > 0 ? Elsevier : null, Ieee.Length > 0 ? Ieee : null, Scholar.Length > 0 ? Scholar : null,
        Provider.Length > 0 ? Provider : null) { ServerSourceKeys = developer };

    public override string ToString() => "ApiCallerKeys { (hidden) }";
}

public sealed record ApiResult<T>(T? Value, ApiProblem? Problem)
{
    public static ApiResult<T> Ok(T value) => new(value, null);
    public static implicit operator ApiResult<T>(ApiProblem problem) => new(default, problem);
}

public sealed record ApiProblem(int Status, string Title, string Detail, IReadOnlyDictionary<string, object?>? Extensions = null);

public sealed record ReviewStarted(Guid Id, string EditKey, string Stage, ReviewLinks Links);

public sealed record ReviewCancelled(Guid Id, string Reason, ReviewLinks Links);

public sealed record ReviewLinks(string Status, string Page);

public sealed record ReviewDownloads(string Archive, string BibTex, string Ris, string ScreenedRis, string Protocol);

public sealed record ReviewCounts(int Identified, int Screened, int Excluded, int Included)
{
    public static ReviewCounts From(ReviewStats s) => new(s.TotalIdentified, PrismaFlowCounts.ScreenedByModel(s), s.Excluded, s.Included);
}

public sealed record ReviewVerdicts(int Checked, int Supported, int PartlySupported, int NotSupported, int Unverifiable, int InsufficientEvidence = 0);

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
    ApiReframe? Reframe = null);

public sealed record ApiReframe(bool Waiting, string Query, int Identified, int Included, int Threshold,
    IReadOnlyList<ApiReframeCount> QueryMatches, IReadOnlyList<ApiReframeSuggestion> Suggestions,
    string? Error, string? Choice, string? ChosenQuery, string? Outcome)
{
    public static ApiReframe From(ReframeFile file, bool waiting) => new(waiting, file.Query, file.Identified, file.Included,
        file.Threshold, Counts(file.QueryMatches),
        file.Suggestions.Select(s => new ApiReframeSuggestion(s.Query, s.Kind, s.Why, Counts(s.Matches))).ToList(),
        file.Error, file.Choice, file.ChosenQuery, file.Outcome);

    private static List<ApiReframeCount> Counts(IEnumerable<ReframeCount> counts) =>
        counts.Select(c => new ApiReframeCount(c.Source, c.Total, c.Error)).ToList();
}

public sealed record ApiReframeSuggestion(string Query, string Kind, string Why, IReadOnlyList<ApiReframeCount> Matches);

public sealed record ApiReframeCount(string Database, int? Total, string? Error);

public sealed class ReframeAnswerBody
{
    public bool Continue { get; init; }

    public string? Query { get; init; }
}

public sealed record ReframeAnswered(Guid Id, string Choice, string? Query, string Next, ReviewLinks Links);
