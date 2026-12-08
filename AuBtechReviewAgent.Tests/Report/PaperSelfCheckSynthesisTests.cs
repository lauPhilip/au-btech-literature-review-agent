using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>Check 11 of the self-check (issue #846): themes that only list their studies are a note, never a fault.</summary>
public class PaperSelfCheckSynthesisTests
{
    private const string Listing = "Smith found a loop [1]. Jones found a gate [2]. Lee reported a log [3]. Kim built a replay [4].";
    private const string Compared = "Logging helps recovery in the studies that tried it [1, 2]. Two studies that replay logs report faster recovery [3, 4], while the one that only stores them does not [1].";

    private static PaperCheckInput Input(params string[] themes) => new()
    {
        Parts = themes.Select((t, i) => new PaperPart($"synthesis-{i + 1}", $"Theme: Theme {i + 1}", PaperPartKind.Theme, t)).ToList(),
    };

    [Fact]
    public void ThemesThatCompareTheirStudiesPass()
    {
        var check = PaperSelfCheck.SynthesisCheck(Input(Compared, "One study logs [1]."));

        Assert.Equal("synthesis", check.Id);
        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.Equal("None of 2 themes walks through its studies one at a time.", check.Summary);
    }

    [Fact]
    public void AThemeThatOnlyListsIsANoteWithItsFirstSentenceAndItsPlace()
    {
        var check = PaperSelfCheck.SynthesisCheck(Input(Compared, Listing));

        Assert.Equal(CheckOutcome.Note, check.Outcome);
        Assert.Equal("1 of 2 themes only lists studies one at a time.", check.Summary);
        var evidence = Assert.Single(check.Evidence);
        Assert.Equal(("Theme: Theme 2", "synthesis-2", "Smith found a loop [1]."), (evidence.Part, evidence.Field, evidence.Text));
        Assert.Equal("4 sentences in 1 run of 4 or more, each citing one different study.", evidence.Detail);

        // Issue #1185: pairs of summaries joined with "and" are still a list.
        var joined = PaperSelfCheck.SynthesisCheck(Input("Smith found a loop [1], and Jones found a gate [2]. Lee reported a log [3], and Kim built a replay [4]."));
        Assert.Equal(CheckOutcome.Note, joined.Outcome);
        Assert.Contains("joins one-study summaries", joined.Explanation);
    }

    [Fact]
    public void APaperWithoutThemesHasNothingToRead()
    {
        Assert.Equal(CheckOutcome.Pass, PaperSelfCheck.SynthesisCheck(Input()).Outcome);
        Assert.Equal("The paper has no theme to read.", PaperSelfCheck.SynthesisCheck(Input("Pending...")).Summary);
    }
}
