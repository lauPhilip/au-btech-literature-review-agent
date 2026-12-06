using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The report of a systematic run (prisma-report.json), one property per PRISMA 2020 item, with the records that go with
// it. TitleItem is item 1, AbstractItem 2, RationaleItem 3, ObjectivesItem 4, EligibilityItem 5, SourcesItem 6,
// SearchStrategyItem 7, SelectionProcessItem 8, BiasAssessmentItem 11, SynthesisMethodsItem 13d (written in code from the
// thematic codebook), SynthesisResultsItem 20a (the overview, followed by one SynthesisSection per theme), DiscussionItem
// 23a, EvidenceLimitationsItem 23b (written by the model and citation-checked), ReviewLimitationsItem 23c (written in
// code), ImplicationsItem and FutureResearchItem 23d, ProtocolItem 24, SupportItem 25 and AvailabilityItem 27. The
// parts after the discussion are empty in runs made before they were written. FutureResearchPoints holds the future
// research as EPICOT points (#850), only for the points the paragraph still holds. With ConclusionAnswersQuestions (#968)
// the conclusion answers the research questions in turn as prose, so the paper prints no list of ResearchAnswers before
// it; runs made before #968, and closings that could not be written, print the list. Every research answer is checked
// against its sources like the conclusion, and its Note is written in code when it cites a secondary study.
// ProtocolHash is the fingerprint printed in the LaTeX header, and Artifact is the diagram, table or list the reviewer
// asked for (null when none). A SynthesisSection's Field is the name the citation check records for its sentences
// ("synthesis-1", ...), so a clicked [n] finds its verdict.
//
// StyleDeltaLog records the language edit of one part: Applied is false when a guard rejected the rewrite (for example
// it changed the length far beyond a copy-edit) and the original was kept, with Note saying why; PromptVersion is the
// edit's prompt (StylisticRefinerUtility.PromptVersion); Before and After are the plain-English measures of the text
// before and kept, and Flags the long noun clusters, paragraphs and sentences left in it (#599). PeerReviewLog is the
// full record of the peer-review pass, written to peer-review-feedback.json so the improvement is auditable: what the
// reviewer flagged, the text before and after, and each SectionRevision with whether the guard in code accepted it.
public class PrismaReport
{
    public string GeneratedAt { get; set; } = "";
    
    public string TitleItem { get; set; } = "Pending...";
    public string AbstractItem { get; set; } = "Pending...";
    
    public string RationaleItem { get; set; } = "Pending...";
    public string ObjectivesItem { get; set; } = "Pending...";
    
    public string EligibilityItem { get; set; } = "Pending...";
    public string SourcesItem { get; set; } = "Pending...";
    public string SearchStrategyItem { get; set; } = "Pending...";
    public string SelectionProcessItem { get; set; } = "Pending...";
    public string BiasAssessmentItem { get; set; } = "Pending...";
    
    public string SynthesisResultsItem { get; set; } = string.Empty;
    public string DiscussionItem { get; set; } = "Pending...";
    public string EvidenceLimitationsItem { get; set; } = "";
    public string ReviewLimitationsItem { get; set; } = "";
    public string ImplicationsItem { get; set; } = "";
    public string FutureResearchItem { get; set; } = "";
    public List<ReviewWriter.FuturePoint> FutureResearchPoints { get; set; } = new();
    public string ConclusionItem { get; set; } = "";
    public bool ConclusionAnswersQuestions { get; set; }

    public List<ResearchAnswer> ResearchAnswers { get; set; } = new();
    
    public string SupportItem { get; set; } = "Pending...";
    public string AvailabilityItem { get; set; } = "Pending...";

    public string ProtocolHash { get; set; } = "";

    public string CitationCheckSummary { get; set; } = "";

    public string ProtocolItem { get; set; } = "";

    public string SynthesisMethodsItem { get; set; } = "";

    public List<SynthesisSection> SynthesisSections { get; set; } = new();

    public string CoverageSummary { get; set; } = "";

    public ReviewArtifact? Artifact { get; set; }
}

public class SynthesisSection
{
    public string Field { get; set; } = "";
    public string ThemeId { get; set; } = "";
    public string Heading { get; set; } = "";
    public string Text { get; set; } = "";
}

public class ResearchAnswer
{
    public int Number { get; set; }
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";

    public string? Note { get; set; }
}

public record StyleDeltaLog(string FieldName, string OriginalText, string RefinedText, bool Applied = true, string Note = "", string PromptVersion = "",
    PlainEnglishMeasures? Before = null, PlainEnglishMeasures? After = null, List<string>? Flags = null);

public record PeerReviewComment(string Section, string Severity, string Issue, string Suggestion);

public class PeerReviewLog
{
    public string GeneratedAt { get; set; } = "";
    public string Verdict { get; set; } = "";
    public List<PeerReviewComment> Comments { get; set; } = new();
    public string SynthesisBefore { get; set; } = "";
    public string SynthesisAfter { get; set; } = "";
    public string DiscussionBefore { get; set; } = "";
    public string DiscussionAfter { get; set; } = "";

    public List<SectionRevision> SectionRevisions { get; set; } = new();
}

public record SectionRevision(string Section, string Before, string After, bool Applied, string Note);
