using System.Net;
using System.Text;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The quick development run (#1395): only a planner that allows it keeps it, its protocol says it is a test run, and
/// its quality step scores at most MaxGrey grey sources, the same ones each time, leaving the rest not assessed with
/// the reason and without fetching their pages. New because no test had more included sources than the cap.
/// </summary>
public class MultivocalQuickRunTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "mlrquick-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private const string PageWords = "Agents forget their tools when the context window fills up. We measured this on forty agent runs.";

    private sealed class Source : IGreySource
    {
        public string Key => "stackexchange";
        public string Name => "Fake";
        public IReadOnlyList<string> LastRawResponses => new[] { "{}" };
        public Task<List<GreyRecord>> SearchAsync(string query, int maxResults) => Task.FromResult(Enumerable.Range(1, 14)
            .Select(i => new GreyRecord($"x:{i}", $"Agents {i}", "A post.", $"https://blog.example.org/post-{i}", "Ana", "blog.example.org", "blogs", null, new Dictionary<string, long>()))
            .ToList());
    }

    private sealed class Web : HttpMessageHandler
    {
        public int Pages;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            bool robots = request.RequestUri!.AbsolutePath == "/robots.txt";
            if (!robots) Interlocked.Increment(ref Pages);
            return Task.FromResult(Respond(robots ? HttpStatusCode.NotFound : HttpStatusCode.OK));
        }

        // The HttpClient that called the handler owns and disposes the response.
        private static HttpResponseMessage Respond(HttpStatusCode status) =>
            new(status) { Content = new StringContent($"<html><body><main><p>{PageWords}</p></main></body></html>", Encoding.UTF8, "text/html") };
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task OnlyAPlannerThatAllowsItKeepsAQuickRun(bool allowed, bool kept)
    {
        var planner = new MultivocalPlanner(new RunStore(_root)) { AllowQuickRun = allowed };
        var plan = MultivocalPlan.Example();
        plan.QuickRun = true;

        var (runId, _) = await planner.CreateAsync(plan);

        Assert.Equal(kept, planner.Load(runId)!.Plan.QuickRun);
        Assert.Equal(kept, new RunStore(_root).ReadProtocol(runId)!.Contains(MultivocalQuickRun.ProtocolLine));
    }

    [Theory]
    [InlineData(true, MultivocalQuickRun.MaxGrey)]
    [InlineData(false, 14)]
    public async Task AQuickRunScoresAtMostTheCapAndLeavesTheRestNotAssessed(bool quick, int scored)
    {
        var store = new RunStore(_root);
        var planner = new MultivocalPlanner(store) { AllowQuickRun = true };
        var plan = MultivocalPlan.Example();
        plan.GreySearches = new List<string> { "stackexchange" };
        plan.GreySearchStrings = new List<string> { "context engineering" };
        plan.QuickRun = quick;
        var (runId, key) = await planner.CreateAsync(plan);
        var searcher = new MultivocalSearcher(store, planner, _ => new Source());
        await searcher.SearchAsync(runId, key);
        var model = new FakeChatService().RespondsWith(prompt => prompt.Contains("SOURCE TARGET DATA")
            ? """{"decision":"Included","reasoning":"On topic.","briefSummary":"A post.","confidence":"high"}"""
            : System.Text.Json.JsonSerializer.Serialize(new { answers = GreyQualityChecklist.ModelItems.Select(i => new { id = i.Id, score = 1, reason = "Because.", quote = "We measured this on forty agent runs." }) }));
        var screener = new MultivocalScreener(store, planner, searcher, () => model, parallelism: 1);
        await screener.ScreenAsync(runId, key);
        var web = new Web();
        var assessor = new MultivocalQualityAssessor(store, planner, searcher, screener,
            new MultivocalPages(store, searcher, new PageFetcher(web, _ => Task.CompletedTask)), () => model, parallelism: 1);

        var file = await assessor.AssessAsync(runId, key);

        Assert.Equal(14, file.Sources.Count);
        Assert.Equal(scored, file.Sources.Count(s => s.Outcome != "Not assessed"));
        Assert.Equal(scored, web.Pages);
        Assert.All(file.Sources.Where(s => s.Outcome == "Not assessed"), s => Assert.Equal(MultivocalQuickRun.Reason, s.NotAssessed));
        if (quick)
            Assert.Equal(MultivocalQuickRun.Kept(MultivocalSecondScreening.SeedOf(runId), file.Sources.Select(s => (s.Address, false))).Order(),
                file.Sources.Where(s => s.Outcome != "Not assessed").Select(s => s.Address).Order());
    }
}
