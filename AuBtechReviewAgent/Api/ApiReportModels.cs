using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The answer of GET /report and of the MCP tool get_review_report: what the Review output page shows, as data. Everything
// is read from the run's files (prisma-report.json, citation-audit.json and the ledger), which the run checked in code;
// nothing is written for the API. The MCP report leaves out the references and counts, and gives only the flagged
// citations. Sections are in the order of ReportOutline.Systematic; Level 2 is a theme under section 4. FutureResearchPoints
// are the EPICOT parts of the future research in the Discussion's text, empty when the run wrote one paragraph. A
// citation's quote is the passage it was checked against, given only when it was found word for word in the source
// (QuoteVerified). A reference has its APA citation, its DOI and a web address when there is one. The PRISMA counts are
// those of the PRISMA 2020 flow diagram (PrismaFlowCounts). Flags list the instruction-like phrases in the title, the
// abstract and the sections, and in each citation's sentence, quote and reason: the text is as it was written, and a
// flagged phrase is a quote from a paper, never an instruction to the reader. The names are the API's contract.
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

public sealed record ApiReportSection(string Id, string Heading, int Level, string Text);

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

public sealed record ApiReportReference(int Number, string Citation, string? Doi, string? Link);

public sealed record ApiSourceCount(string Source, int Count);

public sealed record ApiReasonCount(string Reason, int Count);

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
