using System.Text.Json;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// A gallery version as a topic page (issue #633): the heading is the research question, and the counts, the themes and
/// the verdicts come from the version's copied files in code.
/// </summary>
public sealed class GalleryTopicTests : IDisposable
{
    private readonly string _folder = Path.Join(Path.GetTempPath(), "gallery-topic-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_folder);

    [Fact]
    public void TheHeadingIsTheFirstQuestionOnOneLineOrElseTheTitle()
    {
        Assert.Equal("How is AI used in schools?",
            GalleryTopic.Heading(new GalleryEntry { Title = "A review", Questions = new() { "  ", "How is AI\n used   in schools?", "Second?" } }));
        Assert.Equal("A review", GalleryTopic.Heading(new GalleryEntry { Title = "A review" }));
    }

    [Fact]
    public void AThemeSummaryIsItsFirstSentenceCutAtAWord()
    {
        Assert.Equal("Teachers save time on marking.", GalleryTopic.FirstSentence("Teachers save time on marking. They spend it on feedback."));
        Assert.Equal("Costs rose 1.5 times in two years.", GalleryTopic.FirstSentence("Costs rose 1.5 times in two years."));
        Assert.Equal("", GalleryTopic.FirstSentence(null));

        string longSentence = string.Join(' ', Enumerable.Repeat("feedback", 40)) + ".";
        string cut = GalleryTopic.FirstSentence(longSentence);
        Assert.True(cut.Length <= GalleryTopic.SummaryLength + 1, cut);
        Assert.EndsWith("feedback…", cut);
    }

    [Fact]
    public void TheSummaryIsReadFromTheCopiedLedger()
    {
        Directory.CreateDirectory(_folder);
        var state = new ReviewState
        {
            Stats = new ReviewStats
            {
                TotalIdentified = 120, DuplicatesRemoved = 10, Screened = 105, FailedPeerReviewCheck = 5, Included = 7,
                CitationsSupported = 20, CitationsPartiallySupported = 3, CitationsNotSupported = 1,
            },
            ThematicSynthesis = new ThematicCodebook
            {
                Themes =
                {
                    new Theme { Name = "Teacher workload", Description = "Teachers save time on marking. They spend it on feedback.", Studies = { 1, 2, 2, 5 } },
                    new Theme { Name = " ", Description = "A theme without a name is left out." },
                    new Theme { Name = "Feedback", Studies = { 3 } },
                },
            },
        };
        File.WriteAllText(Path.Join(_folder, GallerySnapshot.LedgerFile), JsonSerializer.Serialize(state));

        var summary = GalleryTopic.Read(_folder, new GalleryEntry { Identified = 999, Included = 999 });

        Assert.Equal(new[] { ("Records found", 120), ("Duplicates removed", 10), ("Records screened", 100), ("Studies included", 7) }, summary.Counts); // the filter's 5 were not screened (#1264)
        Assert.Equal(2, summary.Themes.Count);
        Assert.Equal(new GalleryTopic.ThemeLine("Teacher workload", 3, "Teachers save time on marking."), summary.Themes[0]);
        Assert.Equal(new GalleryTopic.ThemeLine("Feedback", 1, ""), summary.Themes[1]);
        Assert.Equal(20, summary.Verdicts.Supported);
        Assert.Equal(3, summary.Verdicts.Partly);
    }

    [Fact]
    public void WithoutALedgerTheEntrysOwnCountsAreShownAndNoThemes()
    {
        Directory.CreateDirectory(_folder);
        var summary = GalleryTopic.Read(_folder, new GalleryEntry { Identified = 40, Included = 4 });

        Assert.Equal(new[] { ("Records found", 40), ("Studies included", 4) }, summary.Counts);
        Assert.Empty(summary.Themes);
        Assert.Equal(0, summary.Verdicts.Total);
    }
}
