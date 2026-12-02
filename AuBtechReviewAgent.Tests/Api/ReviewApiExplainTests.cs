using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>ReviewApi.ExplainSentence: a sentence of the report in, its citations with verdicts and quotes out.</summary>
[Collection(ApiCollection.Name)]
public class ReviewApiExplainTests
{
    private const string Key = "explain-KEY-8a2c-traceable-api-test";

    [Fact]
    public async Task A_sentence_is_found_however_it_is_spaced_and_cased_and_a_missing_one_is_a_plain_problem()
    {
        using var host = new ApiTestHost();
        var id = await host.RunReviewAsync(host.CreateClient(), Key);
        var api = host.Services.GetRequiredService<ReviewApi>();
        var cited = api.Citations(id).Value!.Citations[0];

        string respaced = "  " + cited.Sentence.ToUpperInvariant().Replace(" ", " \n\t ") + "  ";
        var found = api.ExplainSentence(id, respaced);
        Assert.Null(found.Problem);
        Assert.Equal(cited.Sentence, found.Value!.Sentence);
        Assert.All(found.Value.Citations, c => Assert.Equal(cited.Sentence, c.Sentence));
        Assert.Contains(found.Value.Citations, c => c.Reference == cited.Reference && c.Verdict == cited.Verdict);

        var part = api.ExplainSentence(id, cited.Sentence[..(cited.Sentence.Length / 2 + 15)]);
        Assert.Null(part.Problem);

        var missing = api.ExplainSentence(id, "A sentence that the report does not contain at all.");
        Assert.Equal(404, missing.Problem!.Status);
        Assert.Contains("not in the report", missing.Problem.Title);
        Assert.Equal(400, api.ExplainSentence(id, "   ").Problem!.Status);
        Assert.Equal(400, api.ExplainSentence(id, new string('a', ReviewApi.MaxSentenceLength + 1)).Problem!.Status);
        Assert.Equal(404, api.ExplainSentence(Guid.NewGuid(), cited.Sentence).Problem!.Status);
    }
}
