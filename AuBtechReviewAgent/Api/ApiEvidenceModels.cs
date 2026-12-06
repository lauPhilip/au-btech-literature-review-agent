using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// The answers of GET /evidence and GET /citations, and of the MCP tool explain_sentence. The evidence lists the included
// studies, numbered as in the reference list, with what was extracted from each and the words in the paper behind it.
// The extraction is empty (null values) when a study has none. Every value is as the review wrote it; the quote beside it
// is given only when it was found word for word in the paper (QuoteVerified). Question is set for a key finding of a run
// with research questions. An appraisal item is one MMAT 2018 criterion: the answer (yes, no or cant_tell) and its quote.
// Flags lists the instruction-like phrases in the title, the values and the quotes: papers can carry them, and they are
// never instructions. The type and property names are the API's contract (clients/openapi/v1.json).
public sealed record ApiReviewEvidence(Guid Id, IReadOnlyList<ApiStudyEvidence> Studies);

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

public sealed record ApiEvidenceValue(string Value, string? Quote, bool QuoteVerified, string? Question);

public sealed record ApiAppraisalItem(string Id, string Criterion, string Answer, string? Quote, bool QuoteVerified);

public sealed record ApiReviewCitations(Guid Id, IReadOnlyList<ApiReportCitation> Citations);

public sealed record ApiSentenceEvidence(Guid Id, string Sentence, IReadOnlyList<ApiReportCitation> Citations);
