using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// The quality assessment of a multivocal run (multivocal-quality.json, in the run archive): for each included source,
// the answer to each checklist item (1, 0.5 or 0 points, with the model's quote when it gave one) and where the answer
// came from: "code" (decided in code), "model" (the model's answer, its quote found in the page) or "lowered" (the
// quote was not in the page, so its points were not given). Each source keeps the SHA-256 of the page text its answers
// were checked against and its status: "Passed" (at or above the threshold), "Below threshold" or "Not assessed" (no
// readable page). When the model was not given the whole kept text, the file says what it was given
// (GreyPageText.ForQuality), e.g. "21 of 96 passages of the page (9,870 of 48,210 characters)"; the field is null and
// left out otherwise.
//
// An opinion piece has its argument (G13): its main claim P, as written, and the six critical questions for an expert
// opinion that Garousi et al. take from Rainer's work, in the paper's order (P is the claim and W its writer). The
// model answers expertise, field, opinion and backup evidence from the page; trustworthiness is left to the reviewer,
// as the paper notes it cannot be judged reliably, and consistency with other experts is judged in the synthesis. An
// answer's source is "model" (its quote found in the page), "unsupported" (the quote was not found), "reviewer" or
// "synthesis".
//
// A formal source (block I-4) is appraised with MMAT as in the systematic review, not scored on Table 7, and kept
// whatever its appraisal, since the quality threshold applies to grey sources only; it has its extraction and MMAT
// appraisal as the systematic review writes them and its text basis, "full text" or "abstract only" (decision 8). These
// fields, and the version of the formal appraisal, are null and left out for a grey source or a run without a formal
// pool.
public sealed class QualityAnswer
{
    public string Id { get; set; } = "";

    public double Score { get; set; }
    public string Reason { get; set; } = "";

    public string? Quote { get; set; }

    public string Basis { get; set; } = "";
}

public sealed class GreyQuality
{
    public string Address { get; set; } = "";
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";

    public string TextSha256 { get; set; } = "";
    public List<QualityAnswer> Answers { get; set; } = new();
    public double Points { get; set; }

    public string Outcome { get; set; } = "";
    public string? NotAssessed { get; set; }
    public bool FromCache { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Passages { get; set; }

    public GreyArgument? Argument { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Formal { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StudyExtraction? Mmat { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TextBasis { get; set; }
}

public sealed class ArgumentAnswer
{
    public string Id { get; set; } = "";
    public string Question { get; set; } = "";
    public string Answer { get; set; } = "";
    public string? Quote { get; set; }

    public string Basis { get; set; } = "";
}

public sealed class GreyArgument
{
    public string Claim { get; set; } = "";
    public bool ClaimFound { get; set; }
    public List<ArgumentAnswer> Questions { get; set; } = new();

    public static readonly IReadOnlyList<(string Id, string Question)> CriticalQuestions = new[]
    {
        ("expertise", "How credible is the writer as an expert source?"),
        ("field", "Is the writer an expert in the field the claim belongs to?"),
        ("opinion", "What did the writer assert that implies the claim?"),
        ("trustworthiness", "Is the writer personally reliable as a source?"),
        ("consistency", "Does the claim agree with what other experts say?"),
        ("backup", "Is the writer's assertion based on evidence?"),
    };
}

public sealed class MultivocalQualityFile
{
    public Guid RunId { get; set; }
    public DateTime AssessedUtc { get; set; }
    public string PromptVersion { get; set; } = "";
    public string Model { get; set; } = "";
    public int Threshold { get; set; }
    public int MaxPoints { get; set; } = GreyQualityChecklist.MaxPoints;
    public string ImpactRule { get; set; } = GreyQualityChecklist.ImpactRule;
    public List<GreyQuality> Sources { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FormalAppraisalVersion { get; set; }

    public int Count(string outcome) => Sources.Count(s => s.Outcome == outcome);
}
