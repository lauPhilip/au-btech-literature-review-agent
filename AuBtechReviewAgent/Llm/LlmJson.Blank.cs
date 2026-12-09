namespace AuBtechReviewAgent;

// An answer with no JSON object in it is a blank, not a wrong answer (#1357, #1358). In the 528e935 benchmark runs a
// reasoning model sometimes spent its whole answer on thinking and returned no text: El-Attar lost three of its four
// themes to four such blanks each, and Kozak lost its whole closing to one blank on the last try, after a send-back.
// Such a reply says nothing about the prompt or the checks, so it does not use one of the call's tries. The first blank
// asks again with the request just sent; the second asks with the original prompt, without the send-back text, since a
// send-back can be what the model stalled on. A third blank counts as a try, as before, so a model that never answers
// still fails the call. Each blank is kept in the run's answer log with its problem, and the retry is recorded with the
// form "blank" in llm-calls.json. A reply that holds a "{" is read as JSON and judged as before.
public static partial class LlmJson
{
    public const string BlankForm = "blank";

    public const int BlankRetries = 2;

    public const string BlankProblem = "The answer held no JSON object (an empty or text-only reply), so it was asked for again without using a try.";

    public static bool IsBlank(string? raw) => (raw ?? "").IndexOf('{') < 0;
}
