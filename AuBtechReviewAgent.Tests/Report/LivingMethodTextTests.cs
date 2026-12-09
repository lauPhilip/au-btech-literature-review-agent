using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A living review's methods (decision 0029, step L5): the living mode (PRISMA-LSR item L1) and the changes since the
/// previous version (item L2) are written in code by comparing the two ledgers. A changed part that decides eligibility
/// is not applied to earlier decisions, a changed search part applies to the new search only, and a part the previous
/// version did not record is not reported as a change.
/// </summary>
public class LivingMethodTextTests
{
    private static ReviewState Ledger() => new()
    {
        Method = LivingProfile.Key, SearchQuery = "agent loops", InclusionCriteria = "Agent architecture", SelectedSources = new() { "openalex", "arxiv" },
        YearFrom = 2020, YearTo = 2025, ScreeningPrompt = "screening-v15", RunSettings = new RunSettingsRecord { Model = "model-a" },
        Living = new LivingPlan("quarterly"), Stats = new ReviewStats { RunStartedUtc = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc) },
    };

    public static TheoryData<string, Action<ReviewState>, string?> Changes => new()
    {
        { "Screening prompt", s => s.ScreeningPrompt = "screening-v16", LivingMethodText.KeptAsMade },
        { "Model", s => s.RunSettings = new RunSettingsRecord { Model = "model-b" }, LivingMethodText.KeptAsMade },
        { "Sources", s => s.SelectedSources = new() { "arxiv", "openalex", "crossref" }, LivingMethodText.NewSearchOnly },
        { "Inclusion criteria", s => s.InclusionCriteria = "Agent architecture in industry", LivingMethodText.KeptAsMade },
        { "Sources", s => s.SelectedSources = new() { "arxiv", "openalex" }, null },
        { "Screening prompt", s => s.ScreeningPrompt = null, null },
        { "Years eligible", s => s.YearTo = 2026, null },
        { "Years eligible", s => s.YearFrom = 2018, LivingMethodText.KeptAsMade },
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public void EachPartOfTheMethodIsComparedWithThePreviousVersion(string item, Action<ReviewState> change, string? applied)
    {
        var earlier = Ledger();
        var now = Ledger();
        change(now);
        now.LivingUpdate = new LivingUpdateRecord { ParentVersion = "1", Version = "2" };

        var rows = LivingMethodText.Rows(earlier, now);
        var row = Assert.Single(rows, r => r.Item == item);

        Assert.Equal(applied != null, row.Changed);
        Assert.Equal(applied ?? "", row.AppliedToEarlier);
        Assert.Equal(applied == null ? 0 : 1, rows.Count(r => r.Changed));
        string methods = LivingMethodText.Methods(now, earlier);
        Assert.StartsWith("This is a living review (PRISMA-LSR item L1). It is searched again every 3 months, and the next update is due by 9 March 2027.", methods);
        Assert.Contains(applied == null ? "The methods are the same as in version 1" : $"Since version 1, one part of the method changed: {item.ToLowerInvariant()}", methods);
        Assert.Contains(applied == null ? "unchanged" : row.Now, LivingMethodText.Latex(rows, "1", "tab:A.9", PaperLatex.Escape));
    }

    [Fact]
    public void OnlyALivingReviewHasALivingMode()
    {
        var first = Ledger();
        Assert.DoesNotContain("PRISMA-LSR item L2", LivingMethodText.Methods(first, null));
        first.Method = ReviewMethod.SystematicKey;
        Assert.Equal("", LivingMethodText.Methods(first, null));
    }
}
