using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

// Issue #1139: the Razaq rerun included an arXiv preprint and its PHM Society version as two studies, because their
// titles differ by one word and the arXiv record garbled the author list.
public class NearDuplicateTests
{
    private const string Preprint = "Exploring LLM-based frameworks for fault diagnosis";
    private const string Published = "Exploring LLM-based agentic frameworks for fault diagnosis";

    private static AcademicPaper Paper(string id, string title, int year, string authors, string venue = "Annual Conference of the PHM Society") =>
        new(id, title, "An abstract.", $"Published: {year}", authors.Split('|').ToList(), venue);

    [Theory]
    [InlineData(Preprint, 2025, "Ahmed Farahat|Linxia Vidyaratne|Ahmed Farahat|Chetan Gupta", Published, 2025, "Hyunjoon Lee|Linxia Vidyaratne|Ahmed Farahat|Chetan Gupta", true)]
    [InlineData(Preprint, 2024, "Hyunjoon Lee", Published, 2025, "Hyunjoon Lee", true)]
    [InlineData(Preprint, 2022, "Hyunjoon Lee", Published, 2025, "Hyunjoon Lee", false)]
    [InlineData(Preprint, 2025, "Hyunjoon Lee", Published, 2025, "Ann Roe|Ben Poe", false)]
    [InlineData(Preprint, 2025, "Hyunjoon Lee", "Exploring LLM-based frameworks for crop yield prediction", 2025, "Hyunjoon Lee", false)]
    [InlineData("Agent memory", 2025, "Jane Doe", "Agent planning", 2025, "Jane Doe", false)]
    public void TwoRecordsAreOneStudyWhenTitleYearAndAuthorsAgree(string titleA, int yearA, string authorsA, string titleB, int yearB, string authorsB, bool same) =>
        Assert.Equal(same, NearDuplicate.SameStudy(Paper("A", titleA, yearA, authorsA), Paper("B", titleB, yearB, authorsB)));

    [Theory]
    [InlineData("http://arxiv.org/abs/2509.23113v1", "arXiv", true)]
    [InlineData("S2_1", "Research Square", true)]
    [InlineData("S2_2", "Annual Conference of the PHM Society", false)]
    public void APreprintIsKnownByItsArxivNumberOrServer(string id, string venue, bool preprint) =>
        Assert.Equal(preprint, NearDuplicate.IsPreprint(Paper(id, Preprint, 2025, "Hyunjoon Lee", venue)));
}
