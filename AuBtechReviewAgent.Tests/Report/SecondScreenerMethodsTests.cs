using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The methods text with Llm:SecondScreenerModel (#777): both screening models are named, and the agreement is not
/// called that of one model. Without the setting, the text is word for word what it was. A rapid run's targeted second
/// screening is described in code: the protocol's rule, the method's counts and the audit kappa (decision 0021).
/// </summary>
public class SecondScreenerMethodsTests
{
    private static readonly ReviewStats Dual = new() { Screened = 10, Included = 4, Excluded = 6, DualScreened = 10, ScreeningDisagreements = 1, ScreeningKappa = 0.78 };

    [Fact]
    public void ASecondModelIsNamedForTheSecondScreening()
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = "open-mistral-nemo" };

        string text = MethodsSectionWriter.SelectionProcess(false, Dual, modelName: options.DisplayNameFor("screening"),
            secondModelName: options.DisplayNameFor(LlmOptions.SecondScreeningStage));

        Assert.Contains("screened twice, first by a language model (mistral-small-latest, Mistral API, temperature 0) and then by a second, different language model (open-mistral-nemo, Mistral API, temperature 0), with two independent prompts", text);
        Assert.Contains("agreement between two language models, not inter-rater reliability", text);
        Assert.DoesNotContain("two prompts of the same model", text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("mistral-small-latest")]
    public void WithoutASecondModelTheTextIsAsBefore(string second)
    {
        var options = new LlmOptions { FastModel = "mistral-small-latest", SecondScreenerModel = second };
        string before = MethodsSectionWriter.SelectionProcess(false, Dual, modelName: options.DisplayNameFor("screening"));

        string text = MethodsSectionWriter.SelectionProcess(false, Dual, modelName: options.DisplayNameFor("screening"),
            secondModelName: options.DisplayNameFor(LlmOptions.SecondScreeningStage));

        Assert.Equal(before, text);
        Assert.Contains("screened twice by a language model (mistral-small-latest, Mistral API, temperature 0) with two independent prompts", text);
        Assert.Contains(Agreement.SameModelSentence("screenings"), text);
    }

    [Fact]
    public void ARunScreenedOnceNamesOneModelWhateverTheSetting()
    {
        var once = new ReviewStats { Screened = 10, Included = 4, Excluded = 6 };

        string text = MethodsSectionWriter.SelectionProcess(false, once, modelName: "mistral-small-latest (Mistral API)", secondModelName: "open-mistral-nemo (Mistral API)");

        Assert.Contains("screened once by a language model (mistral-small-latest, Mistral API, temperature 0)", text);
        Assert.DoesNotContain("open-mistral-nemo", text);
    }

    [Fact]
    public void TheProtocolNamesTheSecondModelBeforeTheSearch()
    {
        var dual = new ReviewRequest("agent loops", "Map agent loop safety", "Agent architecture", "Agronomy", 5);
        string Protocol(ReviewRequest request, string? second) =>
            ProtocolWriter.Write(Guid.Empty, request, new[] { "Crossref" }, "mistral-small-latest (Mistral API)", new RunsOptions(), DateTime.UnixEpoch, secondScreeningModel: second);

        Assert.Contains("- Screening at temperature 0 on title, abstract and metadata, done twice with two independent prompts, first by mistral-small-latest (Mistral API) and then by a second model, open-mistral-nemo (Mistral API); disagreements",
            Protocol(dual, "open-mistral-nemo (Mistral API)"));
        Assert.Equal(Protocol(dual, null), Protocol(dual, "mistral-small-latest (Mistral API)"));
        Assert.Contains("- Screening by mistral-small-latest (Mistral API) at temperature 0 on title, abstract and metadata, done twice", Protocol(dual, null));
        Assert.DoesNotContain("open-mistral-nemo", Protocol(dual with { DualScreening = false }, "open-mistral-nemo (Mistral API)"));
    }

    [Fact]
    public void AModelThatTakesNoTemperatureIsSaidToRunAtItsDefault()
    {
        var claude = new LlmOptions { Provider = "Anthropic", FastModel = "mistral-small-latest" }.WithProviderDefaults();
        string model = claude.DisplayNameFor("screening");
        string atDefault = "(claude-haiku-5-5, Anthropic API, the model's default temperature)";

        Assert.Contains($"screened twice by a language model {atDefault} with two independent prompts",
            MethodsSectionWriter.SelectionProcess(false, Dual, modelName: model, temperature: MethodsSectionWriter.DefaultTemperature));
        Assert.Contains($"screened once by a language model {atDefault}",
            MethodsSectionWriter.SelectionProcess(false, new ReviewStats { Screened = 1 }, modelName: model, temperature: MethodsSectionWriter.DefaultTemperature));
        Assert.Contains($"in which a language model {atDefault} saw the record",
            MethodsSectionWriter.DisagreementSentence(new ReviewStats { ScreeningDisagreements = 1, ThirdReadings = 1 }, model, MethodsSectionWriter.DefaultTemperature));
        Assert.Contains($"- Screening by {model} at the model's default temperature on title",
            ProtocolWriter.Write(Guid.Empty, new ReviewRequest("q", "o", "i", "e", 5), new[] { "Crossref" }, model, new RunsOptions(), DateTime.UnixEpoch,
                temperature: claude.PlannedTemperature));
        Assert.Equal(MethodsSectionWriter.ZeroTemperature, new LlmOptions().PlannedTemperature);
        Assert.Equal(MethodsSectionWriter.ZeroTemperature, new LlmOptions { Provider = "OpenAI" }.PlannedTemperature);
    }

    [Fact]
    public void TheLimitationsNameBothModels()
    {
        var state = new ReviewState { DualScreeningRequested = true, Stats = new ReviewStats { DualScreened = 20, Included = 2, FullTextRetrieved = 2 } };

        string two = MethodsSectionWriter.ReviewProcessLimitations(state, "mistral-small-latest (Mistral API)", "m", "open-mistral-nemo (Mistral API)");
        Assert.Contains("screened by the language models mistral-small-latest (Mistral API) and open-mistral-nemo (Mistral API), once each with independent prompts, and no human reviewer", two);

        string one = MethodsSectionWriter.ReviewProcessLimitations(state, "mistral-small-latest (Mistral API)", "m", "mistral-small-latest (Mistral API)");
        Assert.Equal(MethodsSectionWriter.ReviewProcessLimitations(state, "mistral-small-latest (Mistral API)", "m"), one);

        var single = new ReviewState { Stats = new ReviewStats { Included = 2, FullTextRetrieved = 2 } };
        Assert.DoesNotContain("open-mistral-nemo", MethodsSectionWriter.ReviewProcessLimitations(single, "m", "m", "open-mistral-nemo (Mistral API)"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARapidRunSaysWhichRecordsWereScreenedTwiceAndWhy(bool everyTwice)
    {
        var t = new TargetedScreeningRecord { Seed = "3f2a91bc", KappaThreshold = 0.8, Screened = 40, ForIncluded = 6, ForFlagged = 1, Audit = 10, AuditOnly = 8,
            AuditKappa = everyTwice ? 0.52 : 0.86, EveryRecordTwice = everyTwice, ScreenedTwice = everyTwice ? 40 : 15 };
        var stats = new ReviewStats { Screened = 40, Included = 6, Excluded = 34, DualScreened = t.ScreenedTwice, ScreeningDisagreements = 1, ThirdReadings = 1, ScreeningKappa = t.AuditKappa };
        const string Model = "mistral-small-latest (Mistral API)";

        string text = MethodsSectionWriter.SelectionProcess(false, stats, modelName: Model, targeted: t);

        Assert.Contains("each remaining record was screened once by a language model (mistral-small-latest, Mistral API, temperature 0), using its title, authors, date, venue and abstract as returned by the source, and a second time with an independent prompt that works through the criteria in a different order for the 6 records the first screening included, the 1 record whose text held instruction-like phrases and a random audit sample of 10 records (20% of the 40 screened, at least 10, drawn with the seed 3f2a91bc). ", text);
        Assert.Contains(everyTwice ? "kappa on the audit sample was 0.52, below 0.8, so, as the protocol set out, every record was then screened a second time. "
                                   : "kappa on the audit sample was 0.86, at least 0.8, so, as the protocol set out, the other 25 records were screened once. ", text);
        Assert.Contains($"The two screenings agreed on {t.ScreenedTwice - 1} of {t.ScreenedTwice} records screened twice", text);
        Assert.Equal(everyTwice, text.Contains("(Cohen's kappa = 0.52)"));
        Assert.DoesNotContain("Each remaining record was screened twice", text);
        Assert.DoesNotContain("unsure", text);

        var state = new ReviewState { DualScreeningRequested = true, TargetedScreening = t, Stats = stats };
        Assert.Contains(everyTwice ? "screened by the language model m, twice with independent prompts after the audit sample disagreed too often" : "screened by the language model m, once, and a second time for 15 of the 40 records",
            MethodsSectionWriter.ReviewProcessLimitations(state, "m", "m"));
        Assert.Contains(everyTwice ? "Every record was screened once, and every record a second time" : "Every record was screened once, and 15 of 40 a second time",
            AiUseStatement.Methods(state, Guid.Empty));
        Assert.DoesNotContain("Every record was screened twice", AiUseStatement.Methods(state, Guid.Empty));

        var rapid = new ReviewRequest("q", "o", "i", "e", 50, Method: RapidProfile.Key);
        string protocol = ProtocolWriter.Write(Guid.Parse("3f2a91bc-0000-4000-8000-000000000001"), rapid, new[] { "Crossref", "OpenAlex" }, Model, new RunsOptions(), DateTime.UnixEpoch);
        Assert.Contains("a random audit sample of 20% of the screened records, at least 10 (seed 3f2a91bc). If Cohen's kappa on the audit sample is below 0.8, every record is screened a second time.", protocol);
        Assert.DoesNotContain("done twice", protocol);
    }
}
