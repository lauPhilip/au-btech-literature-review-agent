using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Two answers that the API fuzzing found only after tens of thousands of cases (#862): the call limit answers every
/// address of the API, so every operation may answer 429; and a path with dot segments is folded away by the client
/// before it is sent, so it can leave /api/v1 altogether.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReviewApiLimitTests
{
    [Fact]
    public async Task The_description_lists_the_429_problem_of_every_operation()
    {
        using var host = new ApiTestHost();
        var spec = await host.CreateClient().GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        foreach (var path in spec.GetProperty("paths").EnumerateObject().Where(p => p.Name.StartsWith("/api/v1/")))
            foreach (var operation in path.Value.EnumerateObject())
            {
                var responses = operation.Value.GetProperty("responses");
                Assert.True(responses.TryGetProperty("429", out var problem), $"{operation.Name} {path.Name} lists no 429");
                Assert.True(problem.GetProperty("content").TryGetProperty("application/problem+json", out _));
            }
    }

    [Fact]
    public async Task A_key_that_makes_more_calls_than_a_minute_allows_gets_a_429_problem_on_a_read()
    {
        using var host = new ApiTestHost();
        using var client = host.CreateClient();
        HttpResponseMessage? last = null;
        for (int i = 0; i <= ApiEndpoints.CallsPerMinute; i++)
        {
            last?.Dispose();
            using var message = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/reviews/{Guid.NewGuid()}");
            message.Headers.Add(ApiEndpoints.MistralKeyHeader, "limit-test-key-862-not-a-real-key");
            last = await client.SendAsync(message);
            if (i < ApiEndpoints.CallsPerMinute) Assert.Equal(HttpStatusCode.NotFound, last.StatusCode);
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, last!.StatusCode);
        var problem = await ReviewApiTests.ProblemOf(last);
        Assert.Equal(429, problem.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task A_path_of_dot_segments_that_folds_to_the_site_root_is_not_an_API_address()
    {
        using var host = new ApiTestHost();
        using var client = host.CreateClient();
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/reviews/%2e%2e/%2e%2e/..");
        using var response = await client.SendAsync(message);
        Assert.Equal("/", response.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.NotEqual("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }
}
