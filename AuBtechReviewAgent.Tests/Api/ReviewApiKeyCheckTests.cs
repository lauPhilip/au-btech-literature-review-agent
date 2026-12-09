using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A start asks Mistral about the caller's key before it takes a place in the line (issue #856), and counts against the key and the
/// address together. A key for another provider is checked with that provider, and only where the server offers it (#1366).
/// The provider is a fake handler or a fake check: no test here calls the network.
/// </summary>
[Collection(ApiCollection.Name)]
public class ReviewApiKeyCheckTests
{
    private const string GoodKey = "good-KEY-3c1d-key-check-test-do-not-store";
    private const string BadKey = "made-up-KEY-9e2f-key-check-test-do-not-store";

    [Fact]
    public async Task A_refused_key_gets_401_and_takes_no_place_in_the_line()
    {
        using var host = new ApiTestHost();
        host.KeyCheck.Refuse(BadKey);

        var response = await ReviewApiTests.PostAsync(host.CreateClient(), ReviewApiTests.GoodBody(), BadKey);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var problem = await ReviewApiTests.ProblemOf(response);
        Assert.Equal("The Mistral key was refused", problem.GetProperty("title").GetString());
        Assert.Equal(0, host.Engine.Coordinator.Running);
        Assert.Equal(0, host.Engine.Coordinator.Queued);
        Assert.Empty(host.KeysSeenByModel);
        Assert.DoesNotContain(BadKey, host.Logs.All);
    }

    [Fact]
    public async Task A_working_key_starts_as_before()
    {
        using var host = new ApiTestHost();

        var response = await ReviewApiTests.PostAsync(host.CreateClient(), ReviewApiTests.GoodBody(), GoodKey);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Contains(GoodKey, host.KeyCheck.Asked);
    }

    [Fact]
    public async Task A_bad_body_never_asks_Mistral()
    {
        using var host = new ApiTestHost();

        var response = await ReviewApiTests.PostAsync(host.CreateClient(), new { objective = "" }, GoodKey);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(host.KeyCheck.Asked);
    }

    [Fact]
    public async Task A_Mistral_that_does_not_answer_does_not_stop_the_start()
    {
        using var host = new ApiTestHost();
        var hung = new MistralKeyCheck(new HandlerFactory(new StubHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        })), TimeSpan.FromMilliseconds(100));
        using var slow = host.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IMistralKeyCheck>(hung)));

        var response = await ReviewApiTests.PostAsync(slow.CreateClient(), ReviewApiTests.GoodBody(), GoodKey);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
    }

    [Theory]
    [InlineData("OpenAI", "", false, HttpStatusCode.BadRequest, "not offered")]
    [InlineData("OpenAI", "OpenAI", false, HttpStatusCode.Accepted, null)]
    [InlineData("Anthropic", "", true, HttpStatusCode.BadRequest, "needs your own")]
    [InlineData("Ollama", "", false, HttpStatusCode.BadRequest, "not a model provider")]
    public async Task A_key_for_another_provider_starts_only_where_the_server_offers_it(string provider, string preview, bool developer, HttpStatusCode expected, string? reason)
    {
        using var host = new ApiTestHost(devToken: "dev-token-for-provider-tests");
        host.Engine.Llm.OfferOtherProviders = preview.Length > 0;
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/reviews") { Content = JsonContent.Create(ReviewApiTests.GoodBody()) };
        message.Headers.Add(ApiEndpoints.ModelProviderHeader, provider);
        if (developer) message.Headers.Add(ApiEndpoints.DevTokenHeader, "dev-token-for-provider-tests");
        else message.Headers.Add(ApiEndpoints.ModelKeyHeader, GoodKey);
        var client = host.CreateClient();

        var response = await client.SendAsync(message);

        Assert.Equal(expected, response.StatusCode);
        if (reason != null)
        {
            var problem = await ReviewApiTests.ProblemOf(response);
            Assert.Equal("The model provider cannot be used", problem.GetProperty("title").GetString());
            Assert.Contains(reason, problem.GetProperty("detail").GetString());
            Assert.Empty(host.KeyCheck.Asked);
            Assert.Equal(0, host.Engine.Coordinator.Queued + host.Engine.Coordinator.Running);
            return;
        }
        var id = (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();
        await host.WaitForFinishedStatusAsync(client, id);
        Assert.Equal(new[] { GoodKey }, host.KeyCheck.Asked);
        Assert.All(host.KeysSeenByModel, k => Assert.Equal(GoodKey, k));
        string protocol = await File.ReadAllTextAsync(Path.Join(host.Engine.Store.FolderOf(id), "protocol.md"));
        Assert.Contains("gpt-6.2-astra (OpenAI API)", protocol);
        Assert.DoesNotContain("mistral-large-latest", protocol);
        Assert.Equal("mistral-large-latest", host.Engine.Llm.Model);
        string calls = await File.ReadAllTextAsync(Path.Join(host.Engine.Store.FolderOf(id), "llm-calls.json"));
        Assert.Contains("\"UntestedProvider\": \"OpenAI API\"", calls);
        Assert.DoesNotContain(GoodKey, host.Logs.All);
    }

    [Fact]
    public async Task Only_a_401_or_403_from_Mistral_refuses_the_key()
    {
        foreach (var (status, refused) in new[] { (HttpStatusCode.OK, false), (HttpStatusCode.Unauthorized, true), (HttpStatusCode.Forbidden, true),
                     (HttpStatusCode.TooManyRequests, false), (HttpStatusCode.InternalServerError, false), (HttpStatusCode.BadGateway, false),
                     (HttpStatusCode.BadRequest, false) })
        {
            using var response = new HttpResponseMessage(status);
            var check = new MistralKeyCheck(new HandlerFactory(new StubHandler((_, _) => Task.FromResult(response))));
            Assert.Equal(refused, await check.IsRefusedAsync("https://mistral.test/v1", GoodKey));
            foreach (var provider in new[] { ModelProvider.OpenAI, ModelProvider.Anthropic })
                Assert.Equal(refused, await check.IsRefusedAsync(provider, "https://provider.test/v1", GoodKey));
            Assert.Equal(refused || status == HttpStatusCode.BadRequest, await check.IsRefusedAsync(ModelProvider.Gemini, "https://gemini.test/v1beta/openai", GoodKey));
        }
        var broken = new MistralKeyCheck(new HandlerFactory(new StubHandler((_, _) => throw new HttpRequestException("no route"))));
        Assert.False(await broken.IsRefusedAsync("https://mistral.test/v1", GoodKey));
    }

    [Fact]
    public async Task The_check_lists_models_with_the_key_and_asks_again_every_time()
    {
        var seen = new List<HttpRequestMessage>();
        using var first = new HttpResponseMessage(HttpStatusCode.OK);
        using var second = new HttpResponseMessage(HttpStatusCode.OK);
        var check = new MistralKeyCheck(new HandlerFactory(new StubHandler((request, _) =>
        {
            seen.Add(request);
            return Task.FromResult(seen.Count == 1 ? first : second);
        })));

        await check.IsRefusedAsync("https://mistral.test/v1/", GoodKey);
        await check.IsRefusedAsync("https://mistral.test/v1/", GoodKey);

        Assert.Equal(2, seen.Count);
        Assert.All(seen, r =>
        {
            Assert.Equal(HttpMethod.Get, r.Method);
            Assert.Equal("https://mistral.test/v1/models", r.RequestUri!.ToString());
            Assert.Equal(GoodKey, r.Headers.Authorization!.Parameter);
        });

        await check.IsRefusedAsync(ModelProvider.Anthropic, "https://claude.test", GoodKey);
        var claude = seen[^1];
        Assert.Equal("https://claude.test/v1/models", claude.RequestUri!.ToString());
        Assert.Equal(GoodKey, claude.Headers.GetValues("x-api-key").Single());
        Assert.Equal(MistralKeyCheck.AnthropicVersion, claude.Headers.GetValues("anthropic-version").Single());
        Assert.Null(claude.Headers.Authorization);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request, cancellationToken);
    }

    private sealed class HandlerFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
