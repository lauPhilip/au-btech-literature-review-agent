using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Issue #855: an exception inside an API or MCP call is answered as a problem, not as the HTML error page.</summary>
[Collection(ApiCollection.Name)]
public sealed class ApiErrorHandlerTests
{
    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string accept = "text/html")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue.Parse(accept));
        return await client.SendAsync(request);
    }

    [Theory]
    [InlineData("/api/v1/reviews/00000000-0000-0000-0000-0000000000aa/boom")]
    [InlineData("/mcp/boom")]
    public async Task In_production_a_throwing_API_call_gets_a_500_problem_even_for_a_browser(string path)
    {
        using var host = new ApiTestHost(enabled: true, environment: "Production", throwingRoutes: true);
        using var response = await GetAsync(host.CreateClient(), path);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        string body = await response.Content.ReadAsStringAsync();
        Assert.Equal(500, JsonDocument.Parse(body).RootElement.GetProperty("status").GetInt32());
        Assert.DoesNotContain("<html", body);
        Assert.DoesNotContain(ApiTestHost.ThrownSecret, body);
    }

    [Fact]
    public async Task The_log_line_holds_the_run_id_and_the_exception_type_and_nothing_else_of_the_call()
    {
        using var host = new ApiTestHost(enabled: true, environment: "Production", throwingRoutes: true);
        var runId = Guid.NewGuid();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/reviews/{runId}/boom?q=query-text-of-the-caller");
        request.Headers.Add("X-Mistral-Key", "caller-key-0123456789");
        using var response = await host.CreateClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        string logged = string.Join("\n", host.Logs.Lines.Where(l => l.Contains("AuBtechReviewAgent.ApiErrors")));
        Assert.Contains(runId.ToString(), logged);
        Assert.Contains("System.InvalidOperationException", logged);
        Assert.DoesNotContain(ApiTestHost.ThrownSecret, host.Logs.All);
        Assert.DoesNotContain("query-text-of-the-caller", logged);
        Assert.DoesNotContain("caller-key-0123456789", host.Logs.All);
    }

    [Fact]
    public async Task A_throwing_page_keeps_the_HTML_error_page()
    {
        using var host = new ApiTestHost(enabled: true, environment: "Production", throwingRoutes: true);
        using var response = await GetAsync(host.CreateClient(), "/boom");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<html", html);
        Assert.DoesNotContain(ApiTestHost.ThrownSecret, html);
    }
}
