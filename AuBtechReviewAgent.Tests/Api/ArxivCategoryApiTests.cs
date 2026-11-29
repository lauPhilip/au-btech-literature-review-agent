using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #774: arXiv categories through the REST API and the MCP tool, checked as the form's fields are.</summary>
[Collection(ApiCollection.Name)]
public class ArxivCategoryApiTests
{
    private const string Key = "arxiv-KEY-9c2e-traceable-test-do-not-store";

    private static object Body(params string[] categories) => new
    {
        objective = "Map agent loop safety",
        searchWords = "agent loops",
        inclusion = "Agent architecture",
        exclusion = "Agronomy",
        databases = new[] { "arxiv" },
        arxivCategories = categories,
        maxResultsPerSource = 3,
        visualSummary = "none",
    };

    [Fact]
    public async Task A_code_that_is_not_an_arxiv_category_is_refused()
    {
        using var host = new ApiTestHost();
        var response = await ReviewApiTests.PostAsync(host.CreateClient(), Body("cs.SE", "cs.AI)+OR+all:x"), Key);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await ReviewApiTests.ProblemOf(response)).GetProperty("errors").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains(errors, e => e!.Contains("not an arXiv subject category"));
        Assert.Empty(host.KeysSeenByModel);
    }

    [Fact]
    public async Task The_categories_reach_the_protocol_of_the_run()
    {
        using var host = new ApiTestHost();
        var client = host.CreateClient();

        var response = await ReviewApiTests.PostAsync(client, Body("cs.se", "cs.AI"), Key);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await host.WaitForFinishedStatusAsync(client, id);

        string protocol = await File.ReadAllTextAsync(Path.Join(host.Engine.Store.FolderOf(id), "protocol.md"));
        Assert.Contains("only in the subject categories cs.SE or cs.AI", protocol);
    }

    [Fact]
    public async Task The_MCP_tool_refuses_a_bad_code_with_the_reason()
    {
        using var host = new ApiTestHost();
        var options = new HttpClientTransportOptions
        {
            Endpoint = new Uri("http://localhost" + McpSetup.Path),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { [ApiEndpoints.MistralKeyHeader] = Key },
        };
        await using var client = await McpClient.CreateAsync(new HttpClientTransport(options, host.CreateClient()));

        var result = await client.CallToolAsync("start_literature_review", new Dictionary<string, object?>
        {
            ["searchWords"] = "agent loops", ["inclusion"] = "Agent architecture", ["databases"] = new[] { "arxiv" },
            ["arxivCategories"] = new[] { "not a category!" }, ["visualSummary"] = "none",
        });

        Assert.True(result.IsError);
        Assert.Contains("not an arXiv subject category", string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text)));
    }
}
