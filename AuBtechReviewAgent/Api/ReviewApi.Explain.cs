using System;
using System.Linq;
using System.Text.RegularExpressions;
using SpecMatrix = AuBtechReviewAgent.Components.Pages.SpecMatrix;

namespace AuBtechReviewAgent;

// One sentence of the report and the citations behind it, for the MCP tool explain_sentence.
public sealed partial class ReviewApi
{
    /// <summary>The longest sentence explain_sentence accepts; a sentence of the report is far shorter.</summary>
    public const int MaxSentenceLength = 2000;

    /// <summary>
    /// The citations of one sentence of the report. The sentence is matched as the report shows it (markers cleaned,
    /// whitespace and case ignored); a longer text that holds the sentence, or a part of it, also matches.
    /// </summary>
    public ApiResult<ApiSentenceEvidence> ExplainSentence(Guid runId, string? sentence)
    {
        string wanted = Plain(sentence);
        if (wanted.Length == 0)
            return ApiProblems.Invalid("Give the sentence of the report to explain.", new[] { "The sentence is empty." });
        if (wanted.Length > MaxSentenceLength)
            return ApiProblems.Invalid("Give one sentence of the report.", new[] { $"The sentence is longer than {MaxSentenceLength} characters." });
        var all = Citations(runId);
        if (all.Problem != null) return all.Problem;
        var checks = all.Value!.Citations;
        var found = checks.Where(c => Plain(c.Sentence) == wanted).ToList();
        if (found.Count == 0 && wanted.Length >= 15)
            found = checks.Where(c => Plain(c.Sentence) is { Length: >= 15 } s && (s.Contains(wanted, StringComparison.Ordinal) || wanted.Contains(s, StringComparison.Ordinal))).ToList();
        if (found.Count == 0) return ApiProblems.SentenceNotFound();
        return ApiResult<ApiSentenceEvidence>.Ok(new ApiSentenceEvidence(runId, found[0].Sentence, found));
    }

    /// <summary>The sentence as the report shows it: markers cleaned, whitespace collapsed, case ignored.</summary>
    private static string Plain(string? text) => Regex.Replace(SpecMatrix.ScrubAnchors(text ?? ""), @"\s+", " ").Trim().ToLowerInvariant();
}
