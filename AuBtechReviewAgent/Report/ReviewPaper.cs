using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// The paper of a review, in one shape for every kind of review (module design M9). The shared parts are the same for
// all of them: the title, abstract, introduction, results by theme, discussion, declarations and references. What a
// module does differently goes into its own slots: its method sections (written in code from the run's ledger), its
// data figures and tables, the full-width results blocks (an evidence map, an artifact), the subsections and own
// section after the discussion (the citation check; the multivocal review's summary for practitioners, G14, and its
// separate conclusion), and the appendix tables after the references (the systematic review's Tables A.1 to A.3, #139).
// Everything a module puts in a LaTeX slot is drawn in code, never by the model; a section of plain text is escaped by
// the LaTeX builder. A run that did not finish opens with a plain notice written in code (#981). The line under the
// title is a placeholder for the authors, as the tool cannot know who ran the review. The results and discussion may
// open under a heading so the first theme gets the same number as on the report page (#169). The citation keys follow
// the run's references.bib in reference-number order, so a reader can swap the typeset list for BibTeX and keep every
// \cite; empty, or of another length, means "ref1", "ref2", and so on. The front page's facts follow #525. Its property
// names are serialised and stay as they are. Answers closes the results with the full cited answers to the research
// questions when the conclusion answers them as prose, so the certainty table's brief answers have their whole text (#1147).
// DiscussionHeading names the section that holds the discussion and its notes; a rapid brief has no discussion and calls it
// Limitations (decision 0021). Brief holds the parts only a rapid review's brief has (RapidBrief); a paper with one is set
// as a one-column brief (PaperLatex.Brief.cs), and every other paper leaves it null. Living holds a living review's
// version strip and its "Changes in this version" section (LivingPaperText); every other paper leaves it null.
public sealed record PaperSection(string Heading, string Text, string? Latex = null);

public sealed record RapidBrief(string Scope, string MethodBoxLatex, string EvidenceLatex);

public sealed class ReviewPaper
{
    public string? UnfinishedNotice { get; init; }

    public string KindLabel { get; init; } = "";
    public string Title { get; init; } = "";
    public string Authors { get; init; } = PaperDeclarations.AuthorLine;
    public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();
    public string ProtocolHash { get; init; } = "not recorded";
    public string GeneratedAt { get; init; } = "";
    public IReadOnlyList<string> Models { get; init; } = Array.Empty<string>();
    public string Abstract { get; init; } = "";
    public string Rationale { get; init; } = "";
    public string Objectives { get; init; } = "";

    public List<PaperSection> Methods { get; init; } = new();

    public string DataHeading { get; init; } = ReportHeadings.DataDefault;
    public string DataText { get; init; } = "";
    public string DataLatex { get; init; } = "";

    public string ResultsHeading { get; init; } = ReportHeadings.Results;
    public string ResultsText { get; init; } = "";

    public string? ResultsOverviewHeading { get; init; }
    public List<PaperSection> Themes { get; init; } = new();
    public string? CoverageNote { get; init; }
    public PaperSection? Answers { get; init; }
    public List<string> ResultsLatex { get; init; } = new();

    public string DiscussionHeading { get; init; } = "Discussion";

    public string Discussion { get; init; } = "";

    public string? DiscussionOpeningHeading { get; init; }

    public List<PaperSection> DiscussionNotes { get; init; } = new();

    public PaperSection? Summary { get; init; }

    public PaperSection? Conclusion { get; init; }

    public List<PaperSection> Declarations { get; init; } = new();

    public List<string> References { get; init; } = new();

    public string AppendixLatex { get; init; } = "";

    public List<string> ReferenceKeys { get; init; } = new();

    public ArticleInfo? Article { get; init; }

    public RapidBrief? Brief { get; init; }

    public LivingVersionPart? Living { get; init; }
}
