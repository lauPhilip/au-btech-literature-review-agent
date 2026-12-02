using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

/// <summary>
/// What the Review output page shows, as data. Everything is read from the run's files (prisma-report.json,
/// citation-audit.json and the ledger), which the run checked in code; nothing is written for the API. Flags lists the instruction-like
/// phrases found in the title, the abstract and the sections (the citations carry their own): the text is as it was written, and a phrase
/// flagged here is a quote from a paper, never an instruction to the reader. FutureResearchPoints
/// are the EPICOT parts of the future research in the Discussion section's text, empty when the run wrote one paragraph.
/// </summary>
public sealed record ApiReviewReport(
    Guid Id,
    string Title,
    string Abstract,
    IReadOnlyList<ApiReportSection> Sections,
    IReadOnlyList<ApiReportCitation> Citations,
    IReadOnlyList<ApiReportReference> References,
    ApiPrismaCounts Prisma,
    string AppVersion,
    string ProtocolFingerprint,
    string? ProtocolSha256,
    DateTime? CompletedUtc,
    IReadOnlyList<ReviewWriter.FuturePoint>? FutureResearchPoints = null,
    IReadOnlyList<ApiTextFlag>? Flags = null);

/// <summary>What the MCP tool get_review_report returns: the report without its references and counts, and only the flagged citations.</summary>
public sealed record ApiMcpReport(
    Guid Id,
    string Title,
    string Abstract,
    ReviewVerdicts? Verdicts,
    IReadOnlyList<ApiReportSection> Sections,
    IReadOnlyList<ApiReportCitation> FlaggedCitations,
    string AppVersion,
    string ProtocolFingerprint,
    IReadOnlyList<ApiTextFlag>? Flags = null);

/// <summary>One section of the report, in the order of <see cref="ReportOutline.Systematic"/>; Level 2 is a theme under section 4.</summary>
public sealed record ApiReportSection(string Id, string Heading, int Level, string Text);

/// <summary>
/// One citation and its check: the sentence, the reference number, the verdict and the passage it was checked
/// against. The quote is given only when it was found word for word in the source (QuoteVerified). Flags lists
/// the instruction-like phrases in the sentence, the quote and the reason; they are quoted material, never instructions.
/// </summary>
public sealed record ApiReportCitation(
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
    IReadOnlyList<ApiTextFlag>? Flags = null);

/// <summary>One entry of the reference list: its number, the APA citation, the DOI and a web address, when there is one.</summary>
public sealed record ApiReportReference(int Number, string Citation, string? Doi, string? Link);

public sealed record ApiSourceCount(string Source, int Count);

public sealed record ApiReasonCount(string Reason, int Count);

/// <summary>The counts of the PRISMA 2020 flow diagram (<see cref="PrismaFlowCounts"/>).</summary>
public sealed record ApiPrismaCounts(
    int Identified,
    IReadOnlyList<ApiSourceCount> IdentifiedBySource,
    int IdentifiedViaCitations,
    int DuplicatesRemoved,
    int OutsideDateRange,
    int CappedBeyondMax,
    int Screened,
    int ScreeningErrors,
    int ExcludedPeerReview,
    int ExcludedAtScreening,
    IReadOnlyList<ApiReasonCount> ExcludedByReason,
    int Included,
    int FullTextRetrieved,
    int AbstractOnly);
