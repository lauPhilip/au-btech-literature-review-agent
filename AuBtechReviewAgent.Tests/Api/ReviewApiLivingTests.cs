using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Living reviews through the API (decision 0029, step L6): living and updatesRun are refused while the living card is
/// closed; with it open, a start with a plan makes version 1, and updatesRun with that run's edit key makes version 2
/// from the earlier version's own request, here through the .NET client. A missing or wrong edit key, or a run that is not living, starts nothing.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReviewApiLivingTests
{
    private const string Key = "living-KEY-3b9d-traceable-test-do-not-store";

    private static object LivingBody() => new
    {
        searchWords = "agent loops",
        inclusion = "Agent architecture",
        exclusion = "Agronomy",
        databases = new[] { "arxiv" },
        maxResultsPerSource = 3,
        visualSummary = "none",
        dualScreening = false,
        living = new { cadence = "quarterly", retireAfterQuietUpdates = 3 },
    };

    private static async Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid parent, string? editKey)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/reviews");
        message.Content = JsonContent.Create(new { updatesRun = parent });
        message.Headers.Add(ApiEndpoints.MistralKeyHeader, Key);
        if (editKey != null) message.Headers.Add(ApiEndpoints.EditKeyHeader, editKey);
        return await client.SendAsync(message);
    }

    private static async Task<string> DetailOf(HttpResponseMessage response)
    {
        var problem = await ReviewApiTests.ProblemOf(response);
        return problem.TryGetProperty("errors", out var errors) ? string.Join(" ", errors.EnumerateArray().Select(e => e.GetString())) : problem.GetProperty("detail").GetString()!;
    }

    [Fact]
    public async Task LivingIsRefusedWhileItsCardIsClosed()
    {
        await using var host = new ApiTestHost();
        var client = host.CreateClient();

        using var started = await ReviewApiTests.PostAsync(client, LivingBody(), Key);
        Assert.Equal(HttpStatusCode.BadRequest, started.StatusCode);
        Assert.Contains("The review type \"living\" is not available yet.", await DetailOf(started));
        using var update = await UpdateAsync(client, Guid.NewGuid(), "key");
        Assert.Equal(ReviewApi.NotOpen, await DetailOf(update));
        Assert.Empty(host.KeysSeenByModel);
    }

    [Fact]
    public async Task AFinishedLivingRunIsUpdatedWithItsEditKey()
    {
        await using var host = new ApiTestHost(preview: new[] { LivingProfile.Key });
        var client = host.CreateClient();
        using var started = await ReviewApiTests.PostAsync(client, LivingBody(), Key);
        Assert.True(started.StatusCode == HttpStatusCode.Accepted, await started.Content.ReadAsStringAsync());
        var answer = await started.Content.ReadFromJsonAsync<JsonElement>();
        var parent = answer.GetProperty("id").GetGuid();
        string editKey = answer.GetProperty("editKey").GetString()!;
        await host.WaitForFinishedStatusAsync(client, parent);
        Assert.Equal(LivingProfile.Key, host.Engine.LoadState(parent)!.Method);

        using (var missing = await UpdateAsync(client, parent, null)) Assert.Equal(HttpStatusCode.Unauthorized, missing.StatusCode);
        using (var wrong = await UpdateAsync(client, parent, "not-the-key"))
        {
            Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
            Assert.Contains(ReviewApi.UpdateKeyAction, await DetailOf(wrong));
        }
        var plain = await host.RunReviewAsync(client, Key);
        using (var notLiving = await UpdateAsync(client, plain, editKey))
            Assert.Contains($"updatesRun {plain} is not a finished living review on this server.", await DetailOf(notLiving));

        using var dotnet = ClientFlowTests.ClientFor(host, Key);
        var updateId = (await dotnet.UpdateLivingReviewAsync(parent, editKey)).Id;
        await host.WaitForFinishedStatusAsync(client, updateId);
        var state = host.Engine.LoadState(updateId)!;
        Assert.Equal((parent, "1"), (state.LivingUpdate!.ParentRunId, state.LivingUpdate.ParentVersion));
        Assert.Equal(host.Engine.LoadState(parent)!.SearchQuery, state.SearchQuery);
    }
}
