using System.Net;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The MCP server through the SDK's own HTTP client, against the real app with the scripted fake model: the five
/// tools, a whole review started and read through them, the caller's key in a header and never on file, and errors.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReviewMcpTests
{
    private const string Key = "mcp-KEY-41d0-traceable-test-do-not-store";

    private static async Task<McpClient> ConnectAsync(ApiTestHost host, string? key = Key, string? protocolVersion = null)
    {
        var options = new HttpClientTransportOptions
        {
            Endpoint = new Uri("http://localhost" + McpSetup.Path),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = key == null ? new Dictionary<string, string>() : new Dictionary<string, string> { [ApiEndpoints.MistralKeyHeader] = key },
        };
        // No version: the client picks the newest the server speaks. A version pins it, as an older client would.
        var clientOptions = new McpClientOptions { ProtocolVersion = protocolVersion };
        return await McpClient.CreateAsync(new HttpClientTransport(options, host.CreateClient()), clientOptions);
    }

    private static string GetCitedSentence(ApiTestHost host, Guid id) =>
        host.Services.GetRequiredService<ReviewApi>().Citations(id).Value!.Citations[0].Sentence;

    private static async Task<(bool Error, string Text)> CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments)
    {
        var result = await client.CallToolAsync(tool, arguments);
        string text = string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text));
        return (result.IsError == true, text);
    }

    [Fact]
    public async Task The_server_offers_the_nine_tools()
    {
        using var host = new ApiTestHost();
        await using var client = await ConnectAsync(host);
        var names = (await client.ListToolsAsync()).Select(t => t.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        Assert.Equal(new[] { "answer_reframe", "cancel_review", "explain_sentence", "get_review_evidence", "get_review_file", "get_review_report", "get_review_status", "plan_literature_review", "start_literature_review" }, names);
    }

    [Fact]
    public async Task Every_tool_has_an_output_schema_and_honest_annotations()
    {
        using var host = new ApiTestHost();
        await using var client = await ConnectAsync(host);
        var tools = await client.ListToolsAsync();
        Assert.All(tools, t =>
        {
            Assert.NotNull(t.ProtocolTool.OutputSchema);
            Assert.Equal("object", t.ProtocolTool.OutputSchema!.Value.GetProperty("type").GetString());
        });
        var read = tools.Where(t => t.Name.StartsWith("get_", StringComparison.Ordinal) || t.Name is "explain_sentence" or "plan_literature_review").ToList();
        Assert.Equal(6, read.Count);
        Assert.All(read, t =>
        {
            var a = t.ProtocolTool.Annotations!;
            Assert.True(a.ReadOnlyHint);
            Assert.False(a.DestructiveHint);
            Assert.True(a.IdempotentHint);
            Assert.False(a.OpenWorldHint);
        });
        Assert.True(tools.Single(t => t.Name == "cancel_review").ProtocolTool.Annotations!.DestructiveHint);
        Assert.False(tools.Single(t => t.Name == "start_literature_review").ProtocolTool.Annotations!.ReadOnlyHint);
    }

    [Fact]
    public async Task A_tool_answers_with_structured_content_and_the_same_JSON_as_text()
    {
        using var host = new ApiTestHost();
        await using var client = await ConnectAsync(host);
        var result = await client.CallToolAsync("start_literature_review", new Dictionary<string, object?>
        {
            ["searchWords"] = "agent loops", ["inclusion"] = "Agent architecture", ["databases"] = new[] { "arxiv" }, ["visualSummary"] = "none",
        });
        Assert.NotEqual(true, result.IsError);
        var structured = result.StructuredContent!.Value;
        string text = string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text));
        Assert.Equal(structured.GetProperty("id").GetGuid(), JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.String, structured.GetProperty("editKey").ValueKind);
        await host.WaitForRunAsync(structured.GetProperty("id").GetGuid(), TimeSpan.FromSeconds(90));
    }

    [Fact]
    public async Task The_plan_tool_answers_with_the_plan_and_starts_nothing()
    {
        using var host = new ApiTestHost();
        await using var client = await ConnectAsync(host);
        var result = await client.CallToolAsync("plan_literature_review", new Dictionary<string, object?>
        {
            ["searchWords"] = "agent loops", ["inclusion"] = "Agent architecture", ["databases"] = new[] { "arxiv", "scopus" }, ["visualSummary"] = "none",
        });
        Assert.NotEqual(true, result.IsError);
        var plan = result.StructuredContent!.Value;
        Assert.True(plan.GetProperty("canStart").GetBoolean());
        Assert.StartsWith("# Review protocol", plan.GetProperty("protocol").GetString());
        Assert.Contains("Scopus / ScienceDirect: no key", plan.GetProperty("keys").EnumerateArray().Select(k => k.GetString()));
        Assert.Empty(host.KeysSeenByModel);
        Assert.Equal(0, host.Engine.Coordinator.Queued);
        Assert.Empty(Directory.Exists(host.Root) ? Directory.GetDirectories(host.Root) : Array.Empty<string>());

        await using var keyless = await ConnectAsync(host, key: null);
        var (error, text) = await CallAsync(keyless, "plan_literature_review", new() { ["searchWords"] = "agent loops", ["inclusion"] = "x" });
        Assert.True(error);
        Assert.Contains(ApiEndpoints.MistralKeyHeader, text);
    }

    // 2025-11-25 opens with the initialize handshake, as clients built on SDK 1.x do; 2026-07-28 sends the version
    // and the standard headers with every request and has no handshake. The stateless server must answer both.
    [Theory]
    [InlineData("2025-11-25")]
    [InlineData("2026-07-28")]
    public async Task Clients_on_the_older_and_the_newer_protocol_both_reach_the_tools(string version)
    {
        using var host = new ApiTestHost();
        await using var client = await ConnectAsync(host, protocolVersion: version);
        Assert.Equal(version, client.NegotiatedProtocolVersion);
        // The server names itself as the site does, with the version /health gives (#1278).
        Assert.Equal((McpSetup.ServerName, ToolVersion.Number(ToolVersion.Current)), (client.ServerInfo.Name, client.ServerInfo.Version));
        Assert.Equal(9, (await client.ListToolsAsync()).Count);
        var (error, text) = await CallAsync(client, "get_review_status", new() { ["id"] = "not-a-run" });
        Assert.True(error);
        Assert.Contains("run id is not valid", text);
    }

    [Fact]
    public async Task A_review_runs_through_the_tools_with_the_callers_key_only()
    {
        using var host = new ApiTestHost();
        await using var client = await ConnectAsync(host);

        var (error, text) = await CallAsync(client, "start_literature_review", new()
        {
            ["searchWords"] = "agent loops", ["inclusion"] = "Agent architecture", ["exclusion"] = "Agronomy",
            ["objective"] = "Map agent loop safety", ["databases"] = new[] { "arxiv" }, ["visualSummary"] = "none",
        });
        Assert.False(error, text);
        var id = JsonDocument.Parse(text).RootElement.GetProperty("id").GetGuid();

        string stage = "";
        var until = DateTime.UtcNow.AddSeconds(90);
        while (DateTime.UtcNow < until && !RunStages.IsFinishedStage(stage))
        {
            await Task.Delay(ApiTestHost.PollInterval);
            (error, text) = await CallAsync(client, "get_review_status", new() { ["id"] = id.ToString() });
            Assert.False(error, text);
            stage = JsonDocument.Parse(text).RootElement.GetProperty("stage").GetString()!;
        }
        await host.WaitForRunAsync(id, TimeSpan.FromSeconds(30));
        Assert.Equal(RunStages.StageComplete, stage);

        (error, text) = await CallAsync(client, "get_review_report", new() { ["id"] = id.ToString() });
        Assert.False(error, text);
        var report = JsonDocument.Parse(text).RootElement;
        Assert.False(string.IsNullOrEmpty(report.GetProperty("title").GetString()));
        Assert.NotEmpty(report.GetProperty("sections").EnumerateArray());
        Assert.Equal(JsonValueKind.Array, report.GetProperty("flaggedCitations").ValueKind);
        Assert.True(report.GetProperty("verdicts").GetProperty("checked").GetInt32() > 0);

        (error, text) = await CallAsync(client, "get_review_evidence", new() { ["id"] = id.ToString() });
        Assert.False(error, text);
        var studies = JsonDocument.Parse(text).RootElement.GetProperty("studies").EnumerateArray().ToList();
        Assert.NotEmpty(studies);
        Assert.Contains(studies, s => s.GetProperty("keyFindings").EnumerateArray().Any(f => f.GetProperty("quote").ValueKind == JsonValueKind.String));

        string sentence = GetCitedSentence(host, id);
        (error, text) = await CallAsync(client, "explain_sentence", new() { ["id"] = id.ToString(), ["sentence"] = sentence.ToUpperInvariant() });
        Assert.False(error, text);
        Assert.NotEmpty(JsonDocument.Parse(text).RootElement.GetProperty("citations").EnumerateArray());
        (error, text) = await CallAsync(client, "explain_sentence", new() { ["id"] = id.ToString(), ["sentence"] = "This sentence is not in the report at all." });
        Assert.True(error);
        Assert.Contains("not in the report", text);

        foreach (var (kind, expected) in new[] { ("bibtex", "@"), ("ris", "TY"), ("main.tex", "\\documentclass") })
        {
            (error, text) = await CallAsync(client, "get_review_file", new() { ["id"] = id.ToString(), ["file"] = kind });
            Assert.False(error, text);
            Assert.Contains(expected, JsonDocument.Parse(text).RootElement.GetProperty("content").GetString());
        }
        (error, text) = await CallAsync(client, "get_review_file", new() { ["id"] = id.ToString(), ["file"] = "archive" });
        Assert.False(error, text);
        Assert.EndsWith($"/api/workspace/{id}/archive", JsonDocument.Parse(text).RootElement.GetProperty("address").GetString());

        Assert.All(host.KeysSeenByModel, key => Assert.Equal(Key, key));
        foreach (var file in Directory.GetFiles(host.Engine.Store.FolderOf(id), "*", SearchOption.AllDirectories))
            Assert.DoesNotContain(Key, File.ReadAllText(file), StringComparison.Ordinal);
        Assert.DoesNotContain(Key, host.Logs.All);
    }

    [Fact]
    public async Task Without_a_key_or_with_a_bad_id_the_tools_answer_with_an_error()
    {
        using var host = new ApiTestHost();
        await using var client = await ConnectAsync(host, key: null);
        var (error, text) = await CallAsync(client, "start_literature_review", new() { ["searchWords"] = "agent loops", ["inclusion"] = "Agents" });
        Assert.True(error);
        Assert.Contains(ApiEndpoints.MistralKeyHeader, text);
        Assert.Empty(host.KeysSeenByModel);

        (error, text) = await CallAsync(client, "get_review_status", new() { ["id"] = "../../etc" });
        Assert.True(error);
        Assert.Contains("run id is not valid", text);
        (error, _) = await CallAsync(client, "get_review_file", new() { ["id"] = Guid.NewGuid().ToString(), ["file"] = "secrets.json" });
        Assert.True(error);
    }

    [Fact]
    public async Task The_MCP_answer_with_the_edit_key_is_never_compressed()
    {
        using var host = new ApiTestHost();
        // Over HTTPS, as on the server: the opt-out is for HTTPS answers, where BREACH applies.
        var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, br");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        client.DefaultRequestHeaders.Accept.ParseAdd("text/event-stream");
        client.DefaultRequestHeaders.Add(ApiEndpoints.MistralKeyHeader, Key);
        const string call = """
            {"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"start_literature_review",
             "arguments":{"searchWords":"agent loops","inclusion":"Agent architecture","databases":["arxiv"],"visualSummary":"none"}}}
            """;
        using var body = new StringContent(call, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(McpSetup.Path, body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // The SDK may mark its event stream "identity"; anything else would be a compression.
        Assert.All(response.Content.Headers.ContentEncoding, encoding => Assert.Equal("identity", encoding));
        string text = await response.Content.ReadAsStringAsync();
        Assert.Contains("editKey", text);
        var id = Guid.Parse(System.Text.RegularExpressions.Regex.Match(text, "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}").Value);
        await host.WaitForRunAsync(id, TimeSpan.FromSeconds(90));
    }

    [Fact]
    public async Task With_the_switch_off_there_is_no_MCP_server()
    {
        using var host = new ApiTestHost(enabled: false);
        using var body = new StringContent("{}");
        using var response = await host.CreateClient().PostAsync(McpSetup.Path, body);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // Found by the FsCheck search of the API (#817): each of these gave a 500 from the SDK before the server checked them.
    [Theory]
    [InlineData(null, "", 415)]
    [InlineData("text/plain", "{}", 415)]
    [InlineData("application/json; charset=nonsense", "", 415)]
    [InlineData("application/json", "{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"initialize\",\"params\":{\"\":{\"\":\"\"}}}", 400)]
    public async Task A_call_the_SDK_cannot_read_is_a_problem_answer_not_a_500(string? contentType, string body, int status)
    {
        using var host = new ApiTestHost();
        using var request = new HttpRequestMessage(HttpMethod.Post, McpSetup.Path) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };
        request.Content.Headers.Remove("Content-Type");
        if (contentType != null) request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        using var response = await host.CreateClient().SendAsync(request);
        Assert.Equal(status, (int)response.StatusCode);
        var problem = await ReviewApiTests.ProblemOf(response);
        Assert.Equal(status, problem.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task A_JSON_call_with_a_charset_the_server_knows_still_reaches_the_tools()
    {
        using var host = new ApiTestHost();
        using var request = new HttpRequestMessage(HttpMethod.Post, McpSetup.Path)
        { Content = new StringContent("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}", Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        using var response = await host.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("start_literature_review", await response.Content.ReadAsStringAsync());
    }
}
