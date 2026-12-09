using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// The state of the review form and the dashboard, kept across tab switches and page navigation within one circuit:
// the session ID, the fields as typed (research questions and the reviewer's extraction fields one per line, arXiv categories as typed and split with
// ArxivCategories.Split, sent only when arXiv is ticked), the run's latest counters that drive the PRISMA funnel, and
// the ticked sources (keys from SourceCatalog; all ticked by default, those without an API key greyed out and skipped).
// The text fields start empty: the form shows examples as placeholders, and "Try an example" fills them in. Honeypot is
// the form's hidden field: a person leaves it empty, a bot that fills every field does not. FrameKind and FrameElements
// hold the optional question frame as typed (#1026); QuestionFrame gives the chosen kind's elements, or null.
public class UiStateContainer
{
    public Guid CurrentSessionId { get; set; } = Guid.Empty;

    public string SearchQuery { get; set; } = "";
    public string InclusionCriteria { get; set; } = "";
    public string ExclusionCriteria { get; set; } = "";
    public string ReviewObjective { get; set; } = "";
    public string ResearchQuestions { get; set; } = "";
    public string ExtractionFields { get; set; } = "";
    public DateTime DateFrom { get; set; } = new DateTime(2020, 01, 01);
    public DateTime DateTo { get; set; } = DateTime.Today;
    public bool RequirePeerReview { get; set; } = false;
    public bool ReviewScreeningFirst { get; set; } = false;
    public bool BlindScreeningSample { get; set; } = false;
    public bool DualScreening { get; set; } = true;
    public bool CitationChaining { get; set; } = false;
    public string ArtifactKind { get; set; } = ArtifactKinds.ConceptMap;
    public string SynthesisTargetDirective { get; set; } = ArtifactKinds.DefaultInstruction(ArtifactKinds.ConceptMap);
    public string RawJsonLogs { get; set; } = "{\n  \"status\": \"Awaiting execution...\",\n  \"loopState\": \"Idle\"\n}";
    public int TotalIdentified { get; set; } = 0;
    public int ScreenedCount { get; set; } = 0;
    public int ExcludedCount { get; set; } = 0;
    public int IncludedCount { get; set; } = 0;
    
    public ReviewStats Stats { get; set; } = new();
    public List<RemovedRecord> RemovedBeforeScreening { get; set; } = new();
    public List<SearchStringYield> SearchStringYields { get; set; } = new();
    public List<ExclusionReasons.Group> ExclusionGroups { get; set; } = new();

    public int PassedPeerReviewCount { get; set; } = 0;
    public int FailedPeerReviewCount { get; set; } = 0;

    public bool IsSearching { get; set; } = false;

    public string Honeypot { get; set; } = "";

    public HashSet<string> SelectedSources { get; set; } = new(SourceCatalog.AllKeys, StringComparer.OrdinalIgnoreCase);

    public string ArxivCategoriesText { get; set; } = "";

    public string FrameKind { get; set; } = AuBtechReviewAgent.QuestionFrame.None;

    public Dictionary<string, string> FrameElements { get; set; } = new(StringComparer.Ordinal);

    public QuestionFrame? QuestionFrame()
    {
        if (!AuBtechReviewAgent.QuestionFrame.Kinds.TryGetValue(FrameKind, out var parts)) return null;
        var given = parts.Where(p => !string.IsNullOrWhiteSpace(FrameElements.GetValueOrDefault(p.Key)))
            .ToDictionary(p => p.Key, p => FrameElements[p.Key], StringComparer.Ordinal);
        return given.Count == 0 ? null : new AuBtechReviewAgent.QuestionFrame(FrameKind, given);
    }

    public void SetFrame(QuestionFrame? frame)
    {
        FrameKind = frame?.Kind ?? AuBtechReviewAgent.QuestionFrame.None;
        FrameElements = new Dictionary<string, string>(frame?.Elements ?? new Dictionary<string, string>(), StringComparer.Ordinal);
    }
}
