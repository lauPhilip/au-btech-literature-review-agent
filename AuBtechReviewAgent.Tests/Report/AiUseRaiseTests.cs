using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The RAISE parts of the statement on AI use: steps with their model and days, who checked what, validation and limits.</summary>
public class AiUseRaiseTests
{
    private static LlmCallRecord Call(string stage, string model, string day, string? reported = null) =>
        new() { Stage = stage, ModelRequested = model, ModelReported = reported, StartedUtc = day + " 10:00:00.000 UTC" };

    private static ReviewState State(bool human = false, double? kappa = null) => new()
    {
        RunSettings = new RunSettingsRecord { Model = "m-large", AppVersion = "1.2.3+abc" },
        HumanScreeningReviewRequested = human,
        Stats = { HumanReviewed = human ? 4 : 0, HumanOverrides = human ? 1 : 0, DualScreened = kappa == null ? 0 : 10, ScreeningKappa = kappa, CitationsChecked = 5, CitationsSupported = 4, CitationsNotSupported = 1 },
    };

    [Fact]
    public void CallsAreGroupedByStepWithTheirModelsAndDays()
    {
        var steps = AiUseSteps.From(new[]
        {
            Call("screening", "m-small", "2026-11-01"), Call("screening-second", "m-small", "2026-11-02"),
            Call("search-perspectives", "m-large", "2026-11-01", "m-large-2411"), Call("citation-repair", "m-large", "2026-11-03"),
            Call("mystery", "m-large", "2026-11-03"),
        });

        Assert.Equal(new[] { "search strings", "screening", "citation check", "other steps" }, steps.Select(s => s.Name));
        Assert.Equal(2, steps[1].Calls);
        Assert.Equal(new DateTime(2026, 11, 2), steps[1].Last);
        Assert.Equal("m-large (answered as m-large-2411)", steps[0].Models.Single());
        string text = AiUseSteps.StepSentences(steps);
        Assert.Contains("m-small was used from 1 November 2026 to 2 November 2026 for screening (2 calls).", text);
        Assert.Contains("m-large (answered as m-large-2411) was used on 1 November 2026 for search strings (1 call).", text);
    }

    [Fact]
    public void TwoModelsOnTheSameStepTakeTheVerbWere()
    {
        var steps = AiUseSteps.From(new[] { Call("citation-repair", "m-small", "2026-12-03"), Call("citation-repair", "m-large", "2026-12-03") });
        string text = AiUseSteps.StepSentences(steps);
        Assert.Contains("m-small and m-large were used on 3 December 2026 for citation check (2 calls).", text);
        Assert.DoesNotContain("was used", text);
    }

    [Fact]
    public void OnlyStepsWithADayCountAsDated()
    {
        var steps = AiUseSteps.From(new[] { Call("screening", "m", "2026-11-01"), Call("extraction", "m", "") });
        Assert.Equal(1, AiUseSteps.DatedSteps(steps));
    }

    [Fact]
    public void AMissingCallLogGivesNoStepSentences()
    {
        Assert.Equal("", AiUseSteps.StepSentences(AiUseSteps.From(null)));
        Assert.Empty(AiUseSteps.Load(Path.Join(Path.GetTempPath(), "no-such-run-" + Guid.NewGuid().ToString("N"))));
    }

    [Fact]
    public void TheStatementIsUnchangedWithoutTheCallLogAndGainsTheRaisePartsWith()
    {
        var state = State();
        var id = Guid.NewGuid();
        string before = AiUseStatement.Methods(state, id);
        string after = AiUseStatement.Methods(state, id, calls: new[] { Call("screening", "m-small", "2026-11-01") });

        Assert.DoesNotContain("The known limits", before);
        Assert.Contains("not checked by a human reviewer within the tool", before);
        Assert.Contains("m-small was used on 1 November 2026 for screening (1 call).", after);
        Assert.DoesNotContain("not checked by a human reviewer within the tool", after);
        var dual = State(kappa: 0.5);
        dual.DualScreeningRequested = true;
        string withKappa = AiUseStatement.Methods(dual, id, calls: new[] { Call("screening", "m", "2026-11-01") });
        Assert.Equal(1, withKappa.Split("Cohen's kappa").Length - 1);
        Assert.DoesNotContain("The authors wrote the protocol", withKappa);
        Assert.Equal(1, withKappa.Split("were judged supported").Length - 1);
        Assert.DoesNotContain("The citation check judged", withKappa);
        Assert.Contains("The known limits are these.", after);
        Assert.DoesNotContain("not tested", before + after);

        state.RunSettings!.UntestedProvider = "OpenAI API";
        string untested = AiUseStatement.Methods(state, id);
        Assert.Contains("(run " + id + "). The model was reached through the OpenAI API, which TraceableAI's own benchmark reviews have not tested;", untested);
        Assert.Equal(before.Length + AiUseStatement.UntestedModel(state).Length, untested.Length);
    }

    [Fact]
    public void AnUnattendedRunSaysNobodyConfirmedScreeningAndAHumanCheckIsNamed()
    {
        Assert.Contains("it was not used for this run, so nobody confirmed a screening decision", AiUseOversight.Humans(State()));
        Assert.Contains("it was used for this run", AiUseOversight.Humans(State(human: true)));
    }

    [Fact]
    public void ValidationGivesTheKappaOnlyWhenTheRunHasOne()
    {
        Assert.Contains("kappa = 0.71 over 10 records", AiUseOversight.Validation(State(kappa: 0.71)));
        Assert.Contains("Screening has no agreement figure", AiUseOversight.Validation(State()));
        Assert.DoesNotContain("citation", AiUseOversight.Validation(State()));
    }
}
