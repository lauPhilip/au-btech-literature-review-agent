using System.Text.Json;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A whole offline run with Llm:SecondScreenerModel (#777): the second screening goes to its own model, and the call
/// log, the ledger, the protocol, the methods and the statement on AI use all name it. Without it, one model screens.
/// </summary>
public class SecondScreenerRunTests : PipelineFeatureRun
{
    private const string Second = "open-mistral-nemo";

    [Fact]
    public async Task TheSecondScreeningGoesToItsOwnModelAndEveryRecordNamesIt()
    {
        var options = new LlmOptions { SecondScreenerModel = Second };
        var (main, second) = (new FakeChatService().RespondsWith(PipelineTests.Respond), new FakeChatService().RespondsWith(PipelineTests.Respond));
        var engine = new PrismaReviewEngine("test-key", "", null, null, null, new RunsOptions())
        {
            WorkspaceRoot = _root,
            Llm = options,
            ChatFactory = _ => new StageRoutedChatService(main, options, (Second, second)),
            SourceFactory = _ => new PipelineTests.FakeSource(),
            Cache = ReviewCache.Disabled,
            FullTextFetcher = (_, _) => Task.FromResult(new FullTextResult(Array.Empty<DocumentChunk>(), "none (test)", null)),
        };

        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, Request());
        var state = engine.LoadState(runId)!;

        var calls = ReadCalls(engine, runId);
        Assert.True(state.Stats.DualScreened > 0);
        Assert.NotEmpty(second.Prompts);
        Assert.Equal(calls.Count(c => c.Stage == LlmOptions.SecondScreeningStage), second.Prompts.Count);
        Assert.All(second.Prompts, p => Assert.Contains("SECOND, INDEPENDENT screener", p));
        Assert.DoesNotContain(main.Prompts, p => p.Contains("SECOND, INDEPENDENT screener"));
        Assert.All(calls.Where(c => c.Stage == LlmOptions.SecondScreeningStage), c => Assert.Equal(Second, c.Model));
        Assert.All(calls.Where(c => c.Stage != LlmOptions.SecondScreeningStage), c => Assert.Equal("mistral-large-latest", c.Model));
        Assert.Equal(Second, state.RunSettings!.SecondScreenerModel);
        Assert.Null(state.RunSettings.FastModel);

        Assert.Contains("then by a second model, open-mistral-nemo (Mistral API)", engine.ReadProtocol(runId)!);
        string report = File.ReadAllText(Path.Join(engine.Store.FolderOf(runId), "prisma-report.json"));
        Assert.Contains("then by a second, different language model (open-mistral-nemo, Mistral API, temperature 0)", report);
        Assert.Contains("mistral-large-latest (and open-mistral-nemo for the second screening)", AiUseStatement.Methods(state, runId));
    }

    [Fact]
    public async Task WithoutTheSettingOneModelScreensAndTheLedgerHasNoSecondScreener()
    {
        var engine = Engine();
        var runId = Guid.NewGuid();
        await engine.RunReviewAsync(runId, Request());
        var state = engine.LoadState(runId)!;

        Assert.Null(state.RunSettings!.SecondScreenerModel);
        Assert.DoesNotContain("SecondScreenerModel", File.ReadAllText(Path.Join(engine.Store.FolderOf(runId), "transparent-process.json")));
        Assert.Contains("two prompts of the same model", File.ReadAllText(Path.Join(engine.Store.FolderOf(runId), "prisma-report.json")));
    }

    [Fact]
    public void TheStatementOnAiUseSaysWhichModelDidWhich()
    {
        ReviewState With(string? fast, string? second) => new() { RunSettings = new RunSettingsRecord { Model = "mistral-large-latest", FastModel = fast, SecondScreenerModel = second } };

        Assert.Contains("mistral-large-latest (and mistral-small-latest for the first screening and citation checks, and open-mistral-nemo for the second screening)",
            AiUseStatement.Methods(With("mistral-small-latest", Second), Guid.Empty));
        Assert.Contains("using mistral-large-latest, mistral-small-latest and open-mistral-nemo", AiUseStatement.Short(With("mistral-small-latest", Second)));
        Assert.Contains("mistral-large-latest (and mistral-small-latest for screening and citation checks)", AiUseStatement.Methods(With("mistral-small-latest", null), Guid.Empty));
        Assert.Contains("using mistral-large-latest and mistral-small-latest", AiUseStatement.Short(With("mistral-small-latest", null)));
    }

    private static List<(string Stage, string Model)> ReadCalls(PrismaReviewEngine engine, Guid runId)
    {
        using var log = JsonDocument.Parse(File.ReadAllText(Path.Join(engine.Store.FolderOf(runId), "llm-calls.json")));
        return log.RootElement.GetProperty("Calls").EnumerateArray()
            .Select(c => (c.GetProperty("Stage").GetString()!, c.GetProperty("ModelRequested").GetString()!)).ToList();
    }
}
