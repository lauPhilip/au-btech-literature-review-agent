using System;

namespace AuBtechReviewAgent;

public class UiStateContainer
{
    // Tracks the current multi-user isolated session ID across component navigation switches
    public Guid CurrentSessionId { get; set; } = Guid.Empty;

    // Holds the UI dashboard variables across tab switches
    // The text fields start empty: the form shows examples as placeholders, and "Try an example" fills them in.
    public string SearchQuery { get; set; } = "";
    public string InclusionCriteria { get; set; } = "";
    public string ExclusionCriteria { get; set; } = "";
    public string ReviewObjective { get; set; } = "";
    // The research questions as typed, one per line.
    public string ResearchQuestions { get; set; } = "";
    public DateTime DateFrom { get; set; } = new DateTime(2020, 01, 01);
    public DateTime DateTo { get; set; } = DateTime.Today;
    public bool RequirePeerReview { get; set; } = false;
    public bool ReviewScreeningFirst { get; set; } = false;
    public bool DualScreening { get; set; } = true;
    public bool CitationChaining { get; set; } = false;
    public string ArtifactKind { get; set; } = ArtifactKinds.ConceptMap;
    public string SynthesisTargetDirective { get; set; } = ArtifactKinds.DefaultInstruction(ArtifactKinds.ConceptMap);
    public string RawJsonLogs { get; set; } = "{\n  \"status\": \"Awaiting execution...\",\n  \"loopState\": \"Idle\"\n}";
    public int TotalIdentified { get; set; } = 0;
    public int ScreenedCount { get; set; } = 0;
    public int ExcludedCount { get; set; } = 0;
    public int IncludedCount { get; set; } = 0;
    
    // Latest counters of the run shown on the dashboard (drives the PRISMA funnel).
    public ReviewStats Stats { get; set; } = new();
    public List<RemovedRecord> RemovedBeforeScreening { get; set; } = new();
    public List<SearchStringYield> SearchStringYields { get; set; } = new();
    public List<ExclusionReasons.Group> ExclusionGroups { get; set; } = new();

    public int PassedPeerReviewCount { get; set; } = 0;
    public int FailedPeerReviewCount { get; set; } = 0;

    public bool IsSearching { get; set; } = false;

    // The hidden field of the form (Honeypot): a person leaves it empty, a bot that fills every field does not.
    public string Honeypot { get; set; } = "";

    // Source gateways ticked in the dashboard (keys from SourceCatalog). All are ticked by default;
    // ones without an API key are shown greyed out and skipped.
    public HashSet<string> SelectedSources { get; set; } = new(SourceCatalog.AllKeys, StringComparer.OrdinalIgnoreCase);

    // The arXiv categories as typed ("cs.SE, cs.AI"); split with ArxivCategories.Split and sent only when arXiv is ticked.
    public string ArxivCategoriesText { get; set; } = "";
}
