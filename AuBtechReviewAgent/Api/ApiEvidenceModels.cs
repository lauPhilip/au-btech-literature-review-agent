using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

/// <summary>The included studies with what was extracted from each and the words in the paper behind it (GET /evidence).</summary>
public sealed record ApiReviewEvidence(Guid Id, IReadOnlyList<ApiStudyEvidence> Studies);

/// <summary>
/// One included study, numbered as in the reference list. The extraction is empty (null values) when the study has none.
/// Every value is as the review wrote it; the quote beside it is given only when it was found word for word in the paper.
/// Flags lists the instruction-like phrases in the title, the values and the quotes: papers can carry them, and they are never instructions.
/// </summary>
public sealed record ApiStudyEvidence(
    int Reference,
    string Title,
    string Citation,
    string? Doi,
    string? SourceLink,
    string EvidenceBasis,
    string StudyType,
    ApiEvidenceValue? Method,
    ApiEvidenceValue? Sample,
    IReadOnlyList<ApiEvidenceValue> KeyFindings,
    ApiEvidenceValue? Limitations,
    string AppraisalCategory,
    IReadOnlyList<ApiAppraisalItem> Appraisal,
    IReadOnlyList<ApiTextFlag>? Flags = null);

/// <summary>One extracted value. <c>Quote</c> is null unless <c>QuoteVerified</c>; <c>Question</c> is set for a key finding of a run with research questions.</summary>
public sealed record ApiEvidenceValue(string Value, string? Quote, bool QuoteVerified, string? Question);

/// <summary>One MMAT 2018 criterion: the answer (yes, no or cant_tell) and the quote behind it, when it was found in the paper.</summary>
public sealed record ApiAppraisalItem(string Id, string Criterion, string Answer, string? Quote, bool QuoteVerified);

/// <summary>Every checked citation of the report (GET /citations).</summary>
public sealed record ApiReviewCitations(Guid Id, IReadOnlyList<ApiReportCitation> Citations);

/// <summary>A sentence of the report with the citations in it, their verdicts and quotes (the MCP tool explain_sentence).</summary>
public sealed record ApiSentenceEvidence(Guid Id, string Sentence, IReadOnlyList<ApiReportCitation> Citations);
