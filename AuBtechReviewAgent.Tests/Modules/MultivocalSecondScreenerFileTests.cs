using System.Text.Json;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Llm:SecondScreenerModel in the multivocal screening (#792): the screening file names the second model when the
/// second screenings went to another model, and is word for word as before when they did not.
/// </summary>
public class MultivocalSecondScreenerFileTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "mlrsecond-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private sealed class Source : IGreySource
    {
        public string Key => "stackexchange";
        public string Name => "Fake";
        public IReadOnlyList<string> LastRawResponses => new[] { "{}" };
        public Task<List<GreyRecord>> SearchAsync(string query, int maxResults) => Task.FromResult(new List<GreyRecord>
        {
            new("x:1", "Memory for LLM agents", "About memory.", "https://a.example.org/1", "Ana", "a.example.org", "blogs", null, new Dictionary<string, long>()),
            new("x:2", "Baking sourdough bread", "About bread.", "https://b.example.org/2", "Bo", "b.example.org", "blogs", null, new Dictionary<string, long>()),
        });
    }

    private async Task<MultivocalScreeningFile> Screen(LlmOptions options)
    {
        var store = new RunStore(_root);
        var planner = new MultivocalPlanner(store);
        var plan = MultivocalPlan.Example();
        plan.GreySearches = new List<string> { "stackexchange" };
        plan.GreySearchStrings = new List<string> { "context engineering" };
        plan.FormalDatabases = new List<string>();
        var (runId, key) = await planner.CreateAsync(plan);
        var searcher = new MultivocalSearcher(store, planner, _ => new Source());
        await searcher.SearchAsync(runId, key);
        var chat = new FakeChatService().RespondsWith(_ => """{"decision":"Included","reasoning":"On topic.","briefSummary":"A post.","confidence":"high"}""");
        var screener = new MultivocalScreener(store, planner, searcher, () => chat, model: options.ModelFor("screening"), parallelism: 1, modelFor: options.ModelFor);
        return await screener.ScreenAsync(runId, key);
    }

    [Fact]
    public async Task TheFileNamesTheSecondModelWhenItIsAnotherModel()
    {
        var file = await Screen(new LlmOptions { Model = "large-model", FastModel = "small-model", SecondScreenerModel = "other-model" });

        Assert.Equal("small-model", file.Model);
        Assert.Equal("other-model", file.SecondModel);
        Assert.True(file.HasSecondModel);
        Assert.Contains("\"SecondModel\"", JsonSerializer.Serialize(file));
    }

    [Fact]
    public async Task TheFileLeavesTheSecondModelOutWhenOneModelMadeBothScreenings()
    {
        var file = await Screen(new LlmOptions { Model = "large-model", FastModel = "small-model" });

        Assert.Null(file.SecondModel);
        Assert.False(file.HasSecondModel);
        Assert.DoesNotContain("SecondModel", JsonSerializer.Serialize(file));
    }
}
