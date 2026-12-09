using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The living review's MCP tools (decision 0029, step L6): hidden while the living card is closed, and refused by the
/// API's checks if called anyway; with the card open, start_living_review makes version 1 with its plan and
/// update_living_review makes version 2 with that run's edit key, and a wrong key starts nothing.
/// </summary>
[Collection(ApiCollection.Name)]
public class LivingMcpTests
{
    private const string Key = "mcp-living-KEY-7c2e-traceable-test-do-not-store";

    private static async Task<McpClient> ConnectAsync(ApiTestHost host)
    {
        var options = new HttpClientTransportOptions
        {
            Endpoint = new Uri("http://localhost" + McpSetup.Path),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { [ApiEndpoints.MistralKeyHeader] = Key },
        };
        return await McpClient.CreateAsync(new HttpClientTransport(options, host.CreateClient()));
    }

    private static Dictionary<string, object?> Start() => new()
    {
        ["searchWords"] = "agent loops", ["inclusion"] = "Agent architecture", ["exclusion"] = "Agronomy", ["databases"] = new[] { "arxiv" },
        ["cadence"] = "yearly", ["retireAfterQuietUpdates"] = 2,
    };

    private static string TextOf(CallToolResult result) => string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text));

    [Fact]
    public async Task The_living_tools_are_hidden_and_refused_while_the_card_is_closed()
    {
        using var host = new ApiTestHost();
        await using var client = await ConnectAsync(host);
        var names = (await client.ListToolsAsync()).Select(t => t.Name).ToList();
        Assert.DoesNotContain(names, LivingMcpTools.Names.Contains);

        var started = await client.CallToolAsync("start_living_review", Start());
        Assert.True(started.IsError);
        Assert.Contains("The review type \"living\" is not available yet.", TextOf(started));
        var update = await client.CallToolAsync("update_living_review", new Dictionary<string, object?> { ["id"] = Guid.NewGuid().ToString(), ["editKey"] = "key" });
        Assert.True(update.IsError);
        Assert.Contains(ReviewApi.NotOpen, TextOf(update));
        Assert.Empty(host.KeysSeenByModel);
    }

    [Fact]
    public async Task A_living_review_starts_and_updates_through_the_tools()
    {
        using var host = new ApiTestHost(preview: new[] { LivingProfile.Key });
        await using var client = await ConnectAsync(host);
        var tools = await client.ListToolsAsync();
        Assert.All(LivingMcpTools.Names, name => Assert.Contains(tools, t => t.Name == name));
        Assert.All(tools.Where(t => LivingMcpTools.Names.Contains(t.Name)), t => Assert.NotNull(t.ProtocolTool.OutputSchema));

        var started = await client.CallToolAsync("start_living_review", Start());
        Assert.True(started.IsError != true, TextOf(started));
        var answer = started.StructuredContent!.Value;
        var parent = answer.GetProperty("id").GetGuid();
        string editKey = answer.GetProperty("editKey").GetString()!;
        await host.WaitForFinishedStatusAsync(host.CreateClient(), parent);
        var first = host.Engine.LoadState(parent)!;
        Assert.Equal((LivingProfile.Key, "yearly", 2), (first.Method, first.Living!.Cadence, first.Living.RetireAfterQuietUpdates));

        var wrong = await client.CallToolAsync("update_living_review", new Dictionary<string, object?> { ["id"] = parent.ToString(), ["editKey"] = "not-the-key" });
        Assert.True(wrong.IsError);
        Assert.Contains(ReviewApi.UpdateKeyAction, TextOf(wrong));

        var update = await client.CallToolAsync("update_living_review", new Dictionary<string, object?> { ["id"] = parent.ToString(), ["editKey"] = editKey });
        Assert.True(update.IsError != true, TextOf(update));
        var updateId = update.StructuredContent!.Value.GetProperty("id").GetGuid();
        await host.WaitForFinishedStatusAsync(host.CreateClient(), updateId);
        var state = host.Engine.LoadState(updateId)!;
        Assert.Equal((parent, "1"), (state.LivingUpdate!.ParentRunId, state.LivingUpdate.ParentVersion));
        Assert.Equal(first.SearchQuery, state.SearchQuery);
    }
}
