// One more try for a closing part left out on the last try (#1192). In run b8722494 the directions for future research
// lost their only sentence to a check and the paper printed that they could not be written, while the PRISMA checklist
// still called item 23d reported. Now each part KeepPassingParts leaves out is asked for again once, in one call with the
// closing prompt and the reason each part failed. Only the failed parts are taken from the answer, after the same drops
// in code as on the last try; each is held to the same hard checks as before, with the kept parts standing as they are,
// so a part that passes replaces the sentence that says it could not be written and one that fails again keeps it. Every
// outcome is written to the notes. An answer that cannot be read leaves the parts as KeepPassingParts left them.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

public static partial class ReviewWriter
{
    public const string ClosingRetryHeading = "A PART OF YOUR LAST ANSWER FAILED THE CHECKS IN CODE";

    private static async Task<ClosingAnswer> RetryFailedPartsAsync(IChatCompletionService chat, string prompt, ClosingAnswer kept,
        IReadOnlyList<(string Name, string Problem)> failed, Func<ClosingAnswer, string?> hard, string facts, List<string> notes)
    {
        bool Failed(string name) => failed.Any(f => f.Name == name);
        string retry = prompt + $"\n\n{ClosingRetryHeading}. Write the whole answer again; only the part{(failed.Count == 1 ? "" : "s")} named here will be taken from it, so fix {(failed.Count == 1 ? "it" : "them")}:\n"
            + string.Join("\n", failed.Select(f => $"- the {f.Name}: {f.Problem}"));
        ClosingAnswer reply;
        try
        {
            using (LlmStage.Begin("closing"))
                reply = await LlmJson.GetAsync<ClosingAnswer>(chat, retry, LlmJson.JsonMode(0.3), _ => null, repairAttempts: 0);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            notes.Add($"The left-out closing parts were asked for again once, but the answer could not be read, so they stay left out: {ex.Message}");
            return kept;
        }
        ComposeFuture(reply);
        DropUncitedFromClosing(reply, facts, notes);
        var merged = new ClosingAnswer
        {
            Limitations = Failed("limitations of the evidence") ? reply.Limitations : kept.Limitations,
            Implications = Failed("implications") ? reply.Implications : kept.Implications,
            FutureResearch = Failed("directions for future research") ? reply.FutureResearch : kept.FutureResearch,
            FutureResearchPoints = Failed("directions for future research") ? reply.FutureResearchPoints : kept.FutureResearchPoints,
            Conclusion = kept.Conclusion, Answers = kept.Answers,
        };
        var again = new List<(string Name, string Problem)>();
        var result = KeepPassingParts(merged, hard, new List<string>(), again);
        if (result == null)
        {
            notes.Add("The left-out closing parts were written again once with the reason, but failed together with the parts kept, so they stay left out.");
            return kept;
        }
        foreach (var (name, _) in failed.Where(f => again.All(a => a.Name != f.Name)))
            notes.Add($"The {name} was written again once with the reason it failed, passed its checks and is kept.");
        foreach (var (name, problem) in again)
            notes.Add($"The {name} still failed its checks when written again once with the reason, so the paper says it could not be written: {problem}");
        return result;
    }
}
