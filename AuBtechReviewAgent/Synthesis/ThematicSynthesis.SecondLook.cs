using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

/// <summary>
/// A second look at the studies the coding left out (issue #1011). In run f1029d7e a study included at screening was
/// coded as off topic, though its benchmark bore on the question of how agents are evaluated, and the paper then
/// listed an included study it called off topic. Each study the coder gave no code is sent back once, with the
/// research questions in view; a study left out again keeps its place in the evidence map with a reason that says it
/// was included at screening but bears on no research question, so the count of included studies is not overstated.
/// </summary>
public static partial class ThematicSynthesis
{
    /// <summary>The start of the reason for a study left out on the second look too.</summary>
    public const string SecondLookReason = "Included at screening, but on a second coding with the research questions in view it bore on none of them";

    private const string CodingFailedReason = "The coding call failed";

    /// <summary>The extra rule of the second coding prompt.</summary>
    public static string SecondLookRule(IReadOnlyList<int> references) => $"""

        - SECOND LOOK: an earlier coding left {(references.Count == 1 ? $"study {references[0]}" : $"studies {string.Join(", ", references)}")} out as bearing on nothing. Every study here was included at screening against the criteria. Read each finding again against each research question: an evaluation, a benchmark, a measurement or a reported failure can answer a question about how something is evaluated or how it fails. Code the study if any finding bears on a question. Leave it out again only if none does, and then say in "reason" which question comes closest and why the study does not bear on it.
        """;

    /// <summary>
    /// Codes once more the studies the first coding left out with a reason (not those whose call failed). Runs only with
    /// research questions. Returns the new codes, marked <see cref="ThematicCode.SecondLook"/>, and the studies still
    /// left out; when the second call fails, the first reasons stand. Each second-look answer is counted in
    /// <paramref name="reuse"/> like any coding answer.
    /// </summary>
    private static async Task<(List<ThematicCode> Codes, List<UncodedStudy> Uncoded)> SecondLookAsync(
        IChatCompletionService chat, string objective, IReadOnlyList<ReferencedPaper> papers, IReadOnlyDictionary<int, StudyExtraction> byRef,
        IReadOnlyList<string> questions, string criteria, SynthesisCache? cache, int batchSize, List<UncodedStudy> uncoded, SynthesisReuse? reuse = null)
    {
        var codes = new List<ThematicCode>();
        if (questions.Count == 0) return (codes, uncoded);
        var leftOut = uncoded.Where(u => !u.Reason.StartsWith(CodingFailedReason, StringComparison.Ordinal)).Select(u => u.Reference).ToHashSet();
        var again = papers.Where(p => leftOut.Contains(p.ReferenceNumber)).OrderBy(p => p.ReferenceNumber).ToList();
        if (again.Count == 0) return (codes, uncoded);

        var result = uncoded.Where(u => !leftOut.Contains(u.Reference)).ToList();
        foreach (var batch in again.Chunk(Math.Max(1, batchSize)))
        {
            var refs = batch.Select(p => p.ReferenceNumber).ToList();
            var (c, still, reused) = await CodeBatchAsync(chat, objective, batch, byRef, questions, criteria, cache, SecondLookRule(refs));
            // A second-look answer is a coding answer too, so the methods text's count of reused answers includes it.
            if (reuse != null) { reuse.CodingAnswers++; if (reused) reuse.CodingAnswersReused++; }
            if (c.Count == 0 && still.All(u => u.Reason.StartsWith(CodingFailedReason, StringComparison.Ordinal)))
            {
                result.AddRange(uncoded.Where(u => refs.Contains(u.Reference)));
                continue;
            }
            foreach (var code in c) code.SecondLook = true;
            codes.AddRange(c);
            result.AddRange(still.Select(u => new UncodedStudy(u.Reference, $"{SecondLookReason}: {u.Reason}") { SecondLook = true }));
        }
        return (codes, result.OrderBy(u => u.Reference).ToList());
    }

    /// <summary>The clause of the overview on the studies left out on the second look too ("" when there are none).</summary>
    private static string SecondLookClause(IReadOnlyList<UncodedStudy> uncoded, int included)
    {
        int k = uncoded.Count(u => u.SecondLook == true);
        if (k == 0) return "";
        string reason = k == 1
            ? "because a second coding found it to bear on no research question, though it was included at screening"
            : "because a second coding found them to bear on no research question, though they were included at screening";
        return k == uncoded.Count || included == 1 ? $" {reason}" : $", {k} of them {reason}";
    }
}
