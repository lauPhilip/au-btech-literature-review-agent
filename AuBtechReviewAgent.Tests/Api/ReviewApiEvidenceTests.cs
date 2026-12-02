using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The evidence and the citations of a finished review as data: from the run's files, with every quote found in its source.</summary>
[Collection(ApiCollection.Name)]
public class ReviewApiEvidenceTests
{
    private const string Key = "evidence-KEY-5d1e-traceable-api-test";

    /// <summary>The text each paper was checked against: the abstract the run kept, by the paper's reference number.</summary>
    private static Dictionary<int, string> SourceTextByReference(ReviewState state) =>
        state.SynthesizedRecords.ToDictionary(r => r.ReferenceNumber, r =>
            state.Phases.Screening.Where(l => l.PaperId == r.PaperId).Select(l => l.Abstract ?? "").FirstOrDefault() ?? "");

    [Fact]
    public async Task Every_quote_of_the_evidence_and_the_citations_is_found_in_its_source()
    {
        using var host = new ApiTestHost();
        var client = host.CreateClient();
        var id = await host.RunReviewAsync(client, Key);
        var state = host.Engine.LoadState(id)!;
        var sources = SourceTextByReference(state);
        Assert.All(sources.Values, text => Assert.False(string.IsNullOrWhiteSpace(text)));

        var evidence = await client.GetFromJsonAsync<JsonElement>($"/api/v1/reviews/{id}/evidence");
        var studies = evidence.GetProperty("studies").EnumerateArray().ToList();
        Assert.Equal(state.SynthesizedRecords.Count, studies.Count);
        int quotes = 0;
        foreach (var study in studies)
        {
            string source = sources[study.GetProperty("reference").GetInt32()];
            var values = new List<JsonElement> { study.GetProperty("method"), study.GetProperty("sample"), study.GetProperty("limitations") };
            values.AddRange(study.GetProperty("keyFindings").EnumerateArray());
            values.AddRange(study.GetProperty("appraisal").EnumerateArray());
            foreach (var value in values.Where(v => v.ValueKind == JsonValueKind.Object))
            {
                var quote = value.GetProperty("quote");
                if (quote.ValueKind == JsonValueKind.Null) { Assert.False(value.GetProperty("quoteVerified").GetBoolean()); continue; }
                Assert.True(CitationSupportChecker.QuoteOccursIn(quote.GetString(), source), $"not in the source: {quote}");
                quotes++;
            }
        }
        Assert.True(quotes > 0);

        var citations = (await client.GetFromJsonAsync<JsonElement>($"/api/v1/reviews/{id}/citations")).GetProperty("citations").EnumerateArray().ToList();
        Assert.Equal(host.Engine.LoadState(id)!.Stats.CitationsChecked, citations.Count);
        int citationQuotes = 0;
        foreach (var citation in citations)
        {
            Assert.False(string.IsNullOrEmpty(citation.GetProperty("verdict").GetString()));
            Assert.False(string.IsNullOrEmpty(citation.GetProperty("sentence").GetString()));
            var quote = citation.GetProperty("quote");
            if (quote.ValueKind == JsonValueKind.Null) continue;
            Assert.True(citation.GetProperty("quoteVerified").GetBoolean());
            Assert.True(CitationSupportChecker.QuoteOccursIn(quote.GetString(), sources[citation.GetProperty("reference").GetInt32()]), $"not in the source: {quote}");
            citationQuotes++;
        }
        Assert.True(citationQuotes > 0);
    }

    [Theory]
    [InlineData("evidence")]
    [InlineData("citations")]
    public async Task A_run_that_is_not_ready_or_not_there_is_a_problem(string part)
    {
        using var host = new ApiTestHost();
        var client = host.CreateClient();
        var queued = Guid.NewGuid();
        host.Engine.ClaimRun(queued);
        using var notReady = await client.GetAsync($"/api/v1/reviews/{queued}/{part}");
        Assert.Equal(HttpStatusCode.Conflict, notReady.StatusCode);
        Assert.Equal("application/problem+json", notReady.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", notReady.Headers.CacheControl?.ToString());
        using var missing = await client.GetAsync($"/api/v1/reviews/{Guid.NewGuid()}/{part}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task The_OpenAPI_description_lists_both_operations()
    {
        using var host = new ApiTestHost();
        var paths = (await host.CreateClient().GetFromJsonAsync<JsonElement>(ApiEndpoints.OpenApiPath)).GetProperty("paths");
        foreach (var part in new[] { "evidence", "citations" })
        {
            var responses = paths.GetProperty($"/api/v1/reviews/{{id}}/{part}").GetProperty("get").GetProperty("responses");
            Assert.True(responses.TryGetProperty("200", out _) && responses.TryGetProperty("404", out _) && responses.TryGetProperty("409", out _));
        }
    }
}
