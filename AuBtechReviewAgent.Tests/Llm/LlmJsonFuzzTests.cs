using System.Diagnostics;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// FsCheck properties of LlmJson (issue #815): whatever text the model answers with, GetAsync gives an object that the
/// answer type's own validator accepts, or sends it back and ends in an LlmOutputException. It never ends in another exception,
/// never hangs and never returns an object the validator rejects. The answers are real-shaped (a screening decision, a theme
/// list, a counted result) and then truncated, given wrong types, duplicate keys, huge numbers, deep nesting, extra keys,
/// dangerous characters, code fences, chatty text, or a second object. Each property runs 500 cases.
/// </summary>
public class LlmJsonFuzzTests
{
    private const int Cases = 500;

    /// <summary>An answer with numbers, a list of objects and a nullable text: the numeric reads are where a type can overflow.</summary>
    public sealed class Counted
    {
        public int Count { get; set; }
        public long Total { get; set; }
        public double Score { get; set; }
        public decimal Share { get; set; }
        public bool Done { get; set; }
        public List<Part> Parts { get; set; } = new();
        public string? Note { get; set; }
        public static string? Validate(Counted c) => c.Count < 0 ? "count must not be negative." : c.Parts.Count > 50 ? "too many parts." : null;
    }
    public sealed class Part { public string Name { get; set; } = ""; public int[] Pages { get; set; } = Array.Empty<int>(); }

    private const string Screening = "{\"decision\":\"Included\",\"reasoning\":\"Matches the criterion.\",\"briefSummary\":\"A trial.\",\"confidence\":\"high\",\"exclusionReason\":null,\"criteriaParts\":[{\"part\":\"population\",\"met\":\"yes\"}]}";
    private const string Excluded = "{\"decision\":\"Excluded\",\"reasoning\":\"Wrong population.\",\"briefSummary\":\"A survey.\",\"confidence\":\"low\",\"exclusionReason\":\"off-topic\"}";
    private const string Themes = "{\"themes\":[{\"name\":\"Trust\",\"description\":\"How users trust output.\"},{\"name\":\"Cost\",\"description\":\"What it costs.\"}]}";
    private const string Result = "{\"count\":12,\"total\":4000000000,\"score\":0.75,\"share\":12.5,\"done\":true,\"parts\":[{\"name\":\"a\",\"pages\":[1,2]},{\"name\":\"b\",\"pages\":[]}],\"note\":\"fine\"}";

    private static void Holds<T>(FsFuzz.MutatedAnswer answer, Func<T, string?> validate) where T : class
    {
        string text = answer.Text;
        var chat = new FakeChatService().RespondsWith(_ => text);
        var clock = Stopwatch.StartNew();
        var run = Task.Run<(T? Value, Exception? Error)>(async () =>
        {
            try { return (await LlmJson.GetAsync(chat, "Answer.", null, validate), null); }
            catch (Exception e) { return (Value: null, Error: e); }
        });
        if (!run.Wait(TimeSpan.FromSeconds(20))) throw new InvalidOperationException("the parse did not end in 20 seconds");
        var (value, error) = run.Result;
        if (error != null)
        {
            if (error is not LlmOutputException) throw new InvalidOperationException($"ended in {error.GetType().Name}: {error.Message}", error);
            int calls = LlmJson.IsBlank(text) ? 2 + LlmJson.BlankRetries : 2;
            if (chat.Prompts.Count != calls || !chat.Prompts[^1].Contains("REJECTED")) throw new InvalidOperationException("the answer was not sent back once before giving up");
            return;
        }
        if (validate(value!) is { } problem) throw new InvalidOperationException("accepted an object the validator rejects: " + problem);
        if (LlmJson.NullProblem(value!) is { } nullProblem) throw new InvalidOperationException("accepted an object with a null left: " + nullProblem);
        if (clock.Elapsed > TimeSpan.FromSeconds(5)) throw new InvalidOperationException("took " + clock.Elapsed);
    }

    [Fact]
    public void A_mutated_screening_decision_is_accepted_whole_or_sent_back() =>
        FsFuzz.Check("screening", FsFuzz.Answers(Screening, Excluded), a => Holds<ScreeningAnswer>(a, ScreeningAnswer.Validate), Cases, a => a.ToString());

    [Fact]
    public void A_mutated_theme_list_is_accepted_whole_or_sent_back() =>
        FsFuzz.Check("themes", FsFuzz.Answers(Themes), a => Holds<ModelThemeList>(a, ModelThemeList.Problem), Cases, a => a.ToString());

    [Fact]
    public void A_mutated_counted_result_is_accepted_whole_or_sent_back() =>
        FsFuzz.Check("counted", FsFuzz.Answers(Result), a => Holds<Counted>(a, Counted.Validate), Cases, a => a.ToString());

    [Fact]
    public async Task An_unmutated_answer_is_accepted()
    {
        Holds<ScreeningAnswer>(new FsFuzz.MutatedAnswer(Screening, Array.Empty<FsFuzz.Mutation>()), ScreeningAnswer.Validate);
        var chat = new FakeChatService().Returns(Screening);
        Assert.True((await LlmJson.GetAsync<ScreeningAnswer>(chat, "Answer.", null, ScreeningAnswer.Validate)).IsIncluded);
    }
}
