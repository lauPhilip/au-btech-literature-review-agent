using System.IO;
using Microsoft.SemanticKernel.ChatCompletion;

namespace AuBtechReviewAgent;

// Replaying recorded answers in a run (#1396, development only). When the run folder holds replay-answers.json.gz (the
// answers another run kept, in the shape of llm-answers.json.gz), every prompt that run already asked is answered from
// it and only a prompt that changed goes to the model, so a copy run again from a step pays only for what changed. The
// recording service sits around the replay, so the copy's call log and kept answers stay whole. Without the file the
// run asks the model as always.
public sealed partial class MultivocalRunner
{
    public const string ReplayFile = "replay-answers.json.gz";

    private IChatCompletionService ChatFor(string folder)
    {
        var live = _chat!();
        var answers = LlmAnswerLog.TryRead(folder, ReplayFile);
        return answers.Count > 0 ? new ReplayChatCompletionService(answers, live) : live;
    }
}
