using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AuBtechReviewAgent;

// The ledger of a systematic run (transparent-process.json): what the reviewer entered, so a later run can start from
// the same settings, and every step's record, so the run is auditable end to end. Names here are serialised and must
// not change. A property marked to be left out when null (the full-text flags of #366, the retraction check, the seed
// chaining, the cancel time and reason, the self-check counts) keeps the ledger of a run without it exactly as before.
//
// SearchPerspectives are the primary query and the model's variant phrasings actually sent to every source (STORM-style
// multi-perspective search), and SearchStringYields how many records each string found that no earlier one had.
// SelectedSources and UnavailableSources (ticked but with no usable key) feed the PRISMA item 6 text written in code,
// MaxResultsPerSource is the hard per-source cap (item 7), YearFrom and YearTo the year window applied after retrieval
// (0 is no limit) and YearReason a rapid review's stated reason for it (#1430, left out when there is none), Audience who a rapid overview is for (#1460, left out when not given), Living a living review's plan, LivingUpdate what an update of one did and ScreeningPrompt the screening prompt version it used (decision 0029, all left out for other runs), and ArxivCategories the arXiv limit (#774). ProtocolHash is the short fingerprint of the protocol, and
// ProtocolSha256 the hash of protocol.md as written before the search. MemoryReadings hold the server's memory at each
// step (#980); a run stopped by a restart gets the last reading from progress-step.json. FullTextSources say where each
// included paper's full text came from or why there is none. RemovedBeforeScreening lists every record taken out before
// screening with its reason, so the funnel's numbers trace to real papers, and AbstractFills every record whose missing
// abstract was filled from another source's copy of the same DOI before screening, or looked up by its DOI in OpenAlex,
// with that source (#1170, #1300). PriorReviews are the earlier reviews on the
// same subject that the search for reviews kept as background, outside the flow (#1025; every record it found is in
// prior-reviews.json), and BackgroundReferences the ones the
// introduction cites, numbered after the included studies (BackgroundReferences). Extractions
// hold the data extraction and MMAT appraisal (also extraction.json), ThematicSynthesis the codebook (also
// thematic-codebook.json), RunSettings the model, app version, temperatures and prompt fingerprints (details in llm-calls.json), and InputFlags the instruction-like
// phrases in the reviewer's own text that the reviewer confirmed (ReviewInputGuard). FailureMessage says why a run
// stopped early (Failed, Interrupted or Cancelled). Frame is the PICOC or SPIDER frame the reviewer gave the question
// (QuestionFrame, #1026), left out of the ledger when there is none. BlindSample is the blind sample a person screened
// without the model's decisions, with the agreement and how each disagreement was settled (#1029). Reframe is the help
// offered when screening left too few studies: the suggested phrases, their counts and the choice (#1384; also reframe.json).
// TargetedScreening is a rapid run's targeted second screening: the audit draw, its kappa and whether every record was
// then screened twice (TargetedSecondScreening, decision 0021); it is left out of every other run's ledger.
//
// In ReviewStats, ScreeningErrors are records the model could not screen and are not counted as screened; HumanOverrides
// are part of HumanReviewed, IdentifiedViaCitations part of TotalIdentified (PRISMA "other methods"), and
// IdentifiedViaSeedChaining part of that. ScreeningKappa and CodingKappa are Cohen's kappa between the two screenings and
// the two theme codings. CitationsRemoved are citations the second repair pass removed as still unsupported and are not
// in CitationsChecked; CitationsInsufficientEvidence are abstract-only papers whose abstract does not mention the claim.
// OtherLanguage counts the records a rapid run removed because their source names a language other than English, and
// LanguageUnknown the records it kept with no language named (#1429); both are left out of the ledger when 0.
// The progress fields feed the dashboard (RunProgress): the plan, the current step, how far it is (0 to 1) and a detail
// such as "12 of 40 records". ProgressSubject, what the step works on now, is shown live only and never written.
// SourceTextFlags are the instruction-like phrases in one included paper's full text (#366) and what was removed because
// a reader never sees it (#369); Scan names the scan that found them (PromptSafety.ScanVersion), and an older run's
// flags are judged again when counted.
public class ReviewState
{
    public string ReviewId { get; set; } = Guid.NewGuid().ToString();
    public string SearchQuery { get; set; } = "";
    public bool PeerReviewOnlyToggle { get; set; } 
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public ReviewStats Stats { get; set; } = new();
    public string SynthesisTargetDirective { get; set; } = string.Empty;

    public string ReviewObjective { get; set; } = "";
    public List<string> ResearchQuestions { get; set; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public QuestionFrame? Frame { get; set; }
    public string InclusionCriteria { get; set; } = "";
    public string ExclusionCriteria { get; set; } = "";
    public string ArtifactKind { get; set; } = "";
    public ReviewPhases Phases { get; set; } = new();
    public List<PlatformSearchLog> SearchLogs { get; set; } = new();
    public List<IncludedPaperMetricRow> SynthesizedRecords { get; set; } = new();

    public List<string> SearchPerspectives { get; set; } = new();

    public string Method { get; set; } = ReviewMethod.SystematicKey;

    public bool SearchStringsReviewed { get; set; }

    public List<SearchStringYield> SearchStringYields { get; set; } = new();

    public List<string> SelectedSources { get; set; } = new();
    public List<string> UnavailableSources { get; set; } = new();

    public List<string> ArxivCategories { get; set; } = new();

    public int MaxResultsPerSource { get; set; }

    public int YearFrom { get; set; }
    public int YearTo { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? YearReason { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Audience { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LivingPlan? Living { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LivingUpdateRecord? LivingUpdate { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ScreeningPrompt { get; set; }

    public string ProtocolHash { get; set; } = string.Empty;

    public List<MemoryReading> MemoryReadings { get; set; } = new();

    public Dictionary<string, string> FullTextSources { get; set; } = new();

    public Dictionary<string, string> FullTextUrls { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SourceTextFlags>? FullTextFlags { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RetractionCheckFile? RetractionCheck { get; set; }

    public List<StudyExtraction> Extractions { get; set; } = new();

    public string? ProtocolSha256 { get; set; }

    public List<RemovedRecord> RemovedBeforeScreening { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<AbstractFillRecord>? AbstractFills { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<PriorReview>? PriorReviews { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<IncludedPaperMetricRow>? BackgroundReferences { get; set; }

    public bool DualScreeningRequested { get; set; }
    public bool CitationChainingRequested { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SeedChainingRecord? SeedChaining { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TargetedScreeningRecord? TargetedScreening { get; set; }

    public bool HumanScreeningReviewRequested { get; set; }
    public string? HumanScreeningReviewOutcome { get; set; }

    public bool BlindSampleRequested { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BlindSampleRecord? BlindSample { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReframeFile? Reframe { get; set; }

    public RunSettingsRecord? RunSettings { get; set; }

    public List<string> InputFlags { get; set; } = new();

    public ThematicCodebook? ThematicSynthesis { get; set; }

    public string? FailureMessage { get; set; }
    public DateTime? CompletedUtc { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? CancelledUtc { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CancelReason { get; set; }
}

public class ReviewStats 
{ 
    public int TotalIdentified { get; set; } = 0; 
    public int Screened { get; set; } = 0; 
    public int Excluded { get; set; } = 0; 
    public int Included { get; set; } = 0; 
    public string ProcessingStage { get; set; } = "Idle";
    public int PassedPeerReviewCheck { get; set; }
    public int FailedPeerReviewCheck { get; set; }
    public int DuplicatesRemoved { get; set; }
    public int CappedBeyondMaxResults { get; set; }
    public int InvalidCitationsStripped { get; set; }
    public int OutsideDateRange { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int OtherLanguage { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LanguageUnknown { get; set; }
    public int ScreeningErrors { get; set; }
    public int HumanReviewed { get; set; }
    public int HumanOverrides { get; set; }
    public int FullTextRetrieved { get; set; }
    public int QueuePosition { get; set; }
    public int CitationsChecked { get; set; }
    public int CitationsSupported { get; set; }
    public int CitationsPartiallySupported { get; set; }
    public int CitationsNotSupported { get; set; }
    public int CitationsUnverifiable { get; set; }
    public int IdentifiedViaCitations { get; set; }
    public int IdentifiedViaSeedChaining { get; set; }
    public int DualScreened { get; set; }
    public int ScreeningDisagreements { get; set; }
    public int ThirdReadings { get; set; }
    public int ThirdReadingExclusions { get; set; }
    public double? ScreeningKappa { get; set; }
    public int UncertainDecisions { get; set; }
    public int InjectionSuspected { get; set; }
    public int CacheHits { get; set; }
    public int ThemesIdentified { get; set; }
    public int StudiesCoded { get; set; }
    public int StudiesCitedInSynthesis { get; set; }
    public double? CodingKappa { get; set; }
    public int CitationsRepaired { get; set; }
    public int CitationsRemoved { get; set; }
    public int CitationsOutsideTheme { get; set; }
    public int CitationsInsufficientEvidence { get; set; }
    public int CitationsSecondChecked { get; set; }
    public int CitationsUpgradedBySecondCheck { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SelfCheckPassed { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SelfCheckNotes { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? SelfCheckFaults { get; set; }

    public List<string> ProgressPlan { get; set; } = new();
    public string ProgressStep { get; set; } = "";
    public double ProgressFraction { get; set; }
    public string ProgressDetail { get; set; } = "";
    [JsonIgnore] public string ProgressSubject { get; set; } = "";
    public DateTime? RunStartedUtc { get; set; }
}

public class ReviewPhases 
{ 
    public List<ScreeningLog> Screening { get; set; } = new(); 
}

public sealed record SourceTextFlags(string PaperId, string Title, List<SourceFlag> Flags,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    HiddenTextRemoved? Removed = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? Scan = null);
