using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The Origin check of the MCP address (#853): a request that names another origin is refused with a problem, the site's
/// own origin, a listed one and no Origin at all go through.
/// </summary>
[Collection(ApiCollection.Name)]
public class McpOriginTests
{
    private const string Initialize =
        "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\",\"capabilities\":{},\"clientInfo\":{\"name\":\"t\",\"version\":\"1\"}}}";

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string? origin, string contentType = "application/json")
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, McpSetup.Path) { Content = new StringContent(Initialize, Encoding.UTF8) };
        message.Content.Headers.Remove("Content-Type");
        message.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        message.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        if (origin != null) message.Headers.TryAddWithoutValidation("Origin", origin);
        return await client.SendAsync(message);
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(403, doc.RootElement.GetProperty("status").GetInt32());
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("http://evil.example")]
    [InlineData("https://localhost")]
    [InlineData("http://localhost:8080")]
    [InlineData("http://localhost.evil.example")]
    [InlineData("null")]
    [InlineData("not an address")]
    [InlineData("javascript:alert(1)")]
    public async Task A_foreign_origin_is_refused_with_a_problem(string origin)
    {
        using var host = new ApiTestHost();
        using var client = host.CreateClient();
        using var response = await PostAsync(client, origin);
        await AssertRefusedAsync(response);
    }

    [Fact]
    public async Task A_foreign_origin_is_refused_before_the_body_is_read()
    {
        using var host = new ApiTestHost();
        using var client = host.CreateClient();
        using var response = await PostAsync(client, "https://evil.example", "text/plain");
        await AssertRefusedAsync(response);
    }

    [Fact]
    public async Task A_second_origin_header_is_refused()
    {
        using var host = new ApiTestHost();
        using var client = host.CreateClient();
        using var message = new HttpRequestMessage(HttpMethod.Post, McpSetup.Path) { Content = new StringContent(Initialize, Encoding.UTF8, "application/json") };
        message.Headers.TryAddWithoutValidation("Accept", "application/json, text/event-stream");
        message.Headers.TryAddWithoutValidation("Origin", "http://localhost");
        message.Headers.TryAddWithoutValidation("Origin", "https://evil.example");
        using var response = await client.SendAsync(message);
        await AssertRefusedAsync(response);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://localhost")]
    [InlineData("HTTP://LOCALHOST")]
    [InlineData("http://localhost/")]
    public async Task No_origin_and_the_sites_own_origin_go_through(string? origin)
    {
        using var host = new ApiTestHost();
        using var client = host.CreateClient();
        using var response = await PostAsync(client, origin);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task The_public_address_in_the_configuration_is_the_sites_own_origin()
    {
        using var host = new ApiTestHost();
        using var app = host.WithWebHostBuilder(b => b.UseSetting("Site:PublicUrl", "https://reviews.example.org/"));
        using var client = app.CreateClient();
        using var own = await PostAsync(client, "https://reviews.example.org");
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        using var host2 = await PostAsync(client, "http://localhost");
        await AssertRefusedAsync(host2);
    }

    [Fact]
    public async Task An_origin_listed_in_the_configuration_goes_through_and_others_do_not()
    {
        using var host = new ApiTestHost();
        using var app = host.WithWebHostBuilder(b =>
        {
            b.UseSetting("Mcp:AllowedOrigins:0", "https://widget.example.org");
            b.UseSetting("Mcp:AllowedOrigins:1", "https://other.example.org/");
        });
        using var client = app.CreateClient();
        foreach (string listed in new[] { "https://widget.example.org", "https://other.example.org" })
        {
            using var ok = await PostAsync(client, listed);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }
        using var foreign = await PostAsync(client, "https://evil.example");
        await AssertRefusedAsync(foreign);
    }

    [Fact]
    public async Task Other_addresses_do_not_check_the_origin()
    {
        using var host = new ApiTestHost();
        using var client = host.CreateClient();
        using var message = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
        message.Headers.TryAddWithoutValidation("Origin", "https://evil.example");
        using var response = await client.SendAsync(message);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
