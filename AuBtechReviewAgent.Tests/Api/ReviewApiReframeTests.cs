using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The pause for too few studies through the API and MCP (issue #1384 for the run page): a start opts in with
/// reframeWhenTooFew, the status shows the checked suggestions while the run waits, POST /reviews/{id}/reframe answers
/// with the edit key, and a new start names the stopped run in reframesRun so its protocol links them. The fake run
/// includes two studies, one fewer than TopicReframe.MinIncluded.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReviewApiReframeTests
{
    private const string Key = "reframe-KEY-5c2e-traceable-test-do-not-store";

    private const string Suggestions = """{"suggestions":[{"query":"agent fault tolerance","kind":"field term","why":"The field calls it fault tolerance."},{"query":"multi-agent system safety","kind":"broader","why":"A wider subject."},{"query":"LLM agent guardrails","kind":"related angle","why":"Guardrails answer the same questions."}]}""";

    private static ApiTestHost Host() =>
        new(rewriteAnswer: (prompt, answer) => prompt.Contains("Help the person reframe") ? Suggestions : answer);

    private static object Body(Guid? reframesRun = null, string searchWords = "agent loops") => new
    {
        searchWords,
        inclusion = "Agent architecture",
        exclusion = "Agronomy",
        databases = new[] { "arxiv" },
        maxResultsPerSource = 3,
        visualSummary = "none",
        reframeWhenTooFew = true,
        reframesRun,
    };

    private static async Task<(Guid Id, string EditKey)> StartAsync(HttpClient client, object body)
    {
        using var started = await ReviewApiTests.PostAsync(client, body, Key);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var answer = await started.Content.ReadFromJsonAsync<JsonElement>();
        return (answer.GetProperty("id").GetGuid(), answer.GetProperty("editKey").GetString()!);
    }

    private static async Task<JsonElement> WaitForPauseAsync(HttpClient client, Guid id)
    {
        var until = DateTime.UtcNow.AddSeconds(60);
        while (true)
        {
            var status = await client.GetFromJsonAsync<JsonElement>($"/api/v1/reviews/{id}");
            if (status.GetProperty("reframe") is { ValueKind: JsonValueKind.Object } r && r.GetProperty("waiting").GetBoolean()) return status;
            Assert.True(DateTime.UtcNow < until, "the run never paused");
            await Task.Delay(ApiTestHost.PollInterval);
        }
    }

    private static async Task<HttpResponseMessage> AnswerAsync(HttpClient client, Guid id, string? editKey, string? json)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/reviews/{id}/reframe");
        if (json != null) message.Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        if (editKey != null) message.Headers.Add(ApiEndpoints.EditKeyHeader, editKey);
        return await client.SendAsync(message);
    }

    [Fact]
    public async Task The_status_shows_the_suggestions_and_continue_lets_the_run_finish()
    {
        using var host = Host();
        var client = host.CreateClient();
        var (id, editKey) = await StartAsync(client, Body());

        var status = await WaitForPauseAsync(client, id);
        Assert.Equal(RunStages.StageAwaitingReframe, status.GetProperty("stage").GetString());
        var reframe = status.GetProperty("reframe");
        Assert.Equal(2, reframe.GetProperty("included").GetInt32());
        Assert.Equal(TopicReframe.MinIncluded, reframe.GetProperty("threshold").GetInt32());
        var suggestions = reframe.GetProperty("suggestions").EnumerateArray().ToList();
        Assert.Equal(new[] { "agent fault tolerance", "multi-agent system safety", "LLM agent guardrails" }, suggestions.Select(s => s.GetProperty("query").GetString()));
        Assert.All(suggestions, s => Assert.Equal("Google Scholar Gateway", s.GetProperty("matches")[0].GetProperty("database").GetString()));

        using (var missing = await AnswerAsync(client, id, null, """{"continue":true}"""))
            Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        using (var wrong = await AnswerAsync(client, id, "not-the-edit-key", """{"continue":true}"""))
            Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        foreach (string bad in new[] { """{"continue":true,"query":"team cognition"}""", "{}", """{"query":"   "}""", $$"""{"query":"{{new string('a', TopicReframe.MaxQueryLength + 1)}}"}""" })
        {
            using var refused = await AnswerAsync(client, id, editKey, bad);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }
        Assert.True(host.Engine.IsAwaitingReframe(id), "a refused answer leaves the run waiting");

        using (var answered = await AnswerAsync(client, id, editKey, """{"continue":true}"""))
        {
            Assert.Equal(HttpStatusCode.Accepted, answered.StatusCode);
            var body = await answered.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(ReframeFile.Continued, body.GetProperty("choice").GetString());
            Assert.Equal(JsonValueKind.Null, body.GetProperty("query").ValueKind);
        }
        var done = await host.WaitForFinishedStatusAsync(client, id);
        Assert.Equal(RunStages.StageComplete, done.GetProperty("stage").GetString());
        Assert.False(done.GetProperty("reframe").GetProperty("waiting").GetBoolean());
        Assert.Equal(ReframeFile.Continued, done.GetProperty("reframe").GetProperty("choice").GetString());
        Assert.Contains("chose to go on with 2 included studies", done.GetProperty("reframe").GetProperty("outcome").GetString());

        using var again = await AnswerAsync(client, id, editKey, """{"continue":true}""");
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.DoesNotContain(Key, host.Logs.All);
        Assert.DoesNotContain(editKey, host.Logs.All);
    }

    [Fact]
    public async Task A_new_phrase_stops_the_run_and_a_new_start_names_it()
    {
        using var host = Host();
        var client = host.CreateClient();
        var (first, firstKey) = await StartAsync(client, Body());
        await WaitForPauseAsync(client, first);

        using (var early = await ReviewApiTests.PostAsync(client, Body(reframesRun: first, searchWords: "team cognition"), Key))
        {
            Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);
            Assert.Contains("did not stop to search again", (await early.Content.ReadAsStringAsync()));
        }

        using (var answered = await AnswerAsync(client, first, firstKey, """{"query":"  team cognition\n"}"""))
        {
            Assert.Equal(HttpStatusCode.Accepted, answered.StatusCode);
            var body = await answered.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(ReframeFile.Reframed, body.GetProperty("choice").GetString());
            Assert.Equal("team cognition", body.GetProperty("query").GetString());
            Assert.Contains($"{first} as reframesRun", body.GetProperty("next").GetString());
        }
        var stopped = await host.WaitForFinishedStatusAsync(client, first);
        Assert.Equal(RunStages.StageCancelled, stopped.GetProperty("stage").GetString());
        Assert.Equal("team cognition", stopped.GetProperty("reframe").GetProperty("chosenQuery").GetString());

        using (var unknown = await ReviewApiTests.PostAsync(client, Body(reframesRun: Guid.NewGuid()), Key))
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        var (second, secondKey) = await StartAsync(client, Body(reframesRun: first, searchWords: "team cognition"));
        await WaitForPauseAsync(client, second);
        string protocol = File.ReadAllText(Path.Join(host.Engine.Store.FolderOf(second), "protocol.md"));
        Assert.Contains($"searches again with a reframed query after run {first}", protocol);
        Assert.True(host.Engine.SubmitReframe(second, new ReframeChoice(true, null), secondKey));
        await host.WaitForFinishedStatusAsync(client, second);
    }

    [Fact]
    public async Task A_start_without_the_flag_never_pauses_and_has_no_reframe()
    {
        using var host = Host();
        var client = host.CreateClient();
        using var started = await ReviewApiTests.PostAsync(client, ReviewApiTests.GoodBody(), Key);
        var id = (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var done = await host.WaitForFinishedStatusAsync(client, id);
        Assert.Equal(RunStages.StageComplete, done.GetProperty("stage").GetString());
        Assert.Equal(JsonValueKind.Null, done.GetProperty("reframe").ValueKind);
    }

    [Fact]
    public async Task The_MCP_tool_answers_the_pause_with_the_edit_key()
    {
        using var host = Host();
        var (id, editKey) = await StartAsync(host.CreateClient(), Body());
        await WaitForPauseAsync(host.CreateClient(), id);

        var options = new HttpClientTransportOptions
        {
            Endpoint = new Uri("http://localhost" + McpSetup.Path),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { [ApiEndpoints.MistralKeyHeader] = Key },
        };
        await using var mcp = await McpClient.CreateAsync(new HttpClientTransport(options, host.CreateClient()));
        var refused = await mcp.CallToolAsync("answer_reframe", new Dictionary<string, object?> { ["id"] = id.ToString(), ["editKey"] = "wrong", ["continue"] = true });
        Assert.True(refused.IsError);
        var result = await mcp.CallToolAsync("answer_reframe", new Dictionary<string, object?> { ["id"] = id.ToString(), ["editKey"] = editKey, ["continue"] = true });
        Assert.NotEqual(true, result.IsError);
        Assert.Contains("\"choice\":\"continue\"", string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text)));
        await host.WaitForFinishedStatusAsync(host.CreateClient(), id);
    }
}
