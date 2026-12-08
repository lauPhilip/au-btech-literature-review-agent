using System;
using System.Collections.Generic;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>A chapter in a book series is a book chapter, not a journal article (issue #677, run 8942b961).</summary>
public class BookChapterVenueTests
{
    private static IncludedPaperMetricRow Row(int n, string venueType) => new() { ReferenceNumber = n, Year = 2025, Category = "OpenAlex", VenueType = venueType };

    [Fact]
    public void A_book_series_venue_is_a_book_chapter_not_a_journal()
    {
        var paper = new AcademicPaper("OPENALEX:1", "Fault tolerance in robots", "abstract", "Published: 2024", new List<string> { "Ann Lee" },
            "Advances in computational intelligence and robotics book series", "10.4018/979-8-3693-0000-0.ch007", null);
        Assert.Equal(ApaCitationBuilder.BookChapters, ApaCitationBuilder.Build(paper).VenueType);

        var journal = new AcademicPaper("OPENALEX:2", "Fault tolerance", "abstract", "Published: 2024", new List<string> { "Ann Lee" },
            "Journal of Agent Systems", "10.1000/x", null);
        Assert.Equal("Journals", ApaCitationBuilder.Build(journal).VenueType);
    }

    [Fact]
    public void The_venue_sentence_counts_a_book_chapter_apart_from_the_journals()
    {
        string text = MethodsSectionWriter.IncludedSet(new[] { Row(1, "Journals"), Row(2, ApaCitationBuilder.BookChapters), Row(3, "Journals"), Row(4, "Preprints") });
        Assert.Contains("By venue type: 2 journal, 1 book chapter and 1 preprint or unknown.", text);
        // Without one, the sentence reads as it always did.
        Assert.Contains("By venue type: 1 journal and 1 preprint or unknown.",
            MethodsSectionWriter.IncludedSet(new[] { Row(1, "Journals"), Row(4, "Preprints") }));
    }

    [Fact]
    public void A_venue_group_with_no_paper_is_left_out_and_the_and_stays_right()
    {
        Assert.Contains("By venue type: 3 journal.", MethodsSectionWriter.IncludedSet(new[] { Row(1, "Journals"), Row(2, "Journals"), Row(3, "Journals") }));
        Assert.Contains("By venue type: 1 journal and 1 conference.", MethodsSectionWriter.IncludedSet(new[] { Row(1, "Journals"), Row(2, "Conferences") }));
        string text = MethodsSectionWriter.IncludedSet(new[] { Row(1, "Journals"), Row(2, "Transactions"), Row(3, "Conferences"), Row(4, "Preprints") });
        Assert.Contains("By venue type: 2 journal, 1 conference and 1 preprint or unknown.", text);
        var chained = new[] { Row(1, "Journals"), Row(2, "Journals"), Row(3, "Conferences") };
        chained[2].Origin = PrismaReviewEngine.OriginCitations;
        chained[1].Origin = PrismaReviewEngine.OriginSeedChaining;
        Assert.Contains("By the source that first returned them: 2 from citation chaining, 1 from OpenAlex.", MethodsSectionWriter.IncludedSet(chained));
        Assert.DoesNotContain(" 0 ", text.Substring(text.IndexOf("By venue type", StringComparison.Ordinal)));
    }

    [Fact]
    public void RunB0ead76c_TheAbstractFactsNameATransactionsArticleInTheSingular()
    {
        // Issue #965: the facts for the abstract said "1 transactions", and the abstract read "one transactions article".
        Assert.Equal("1 article in a transactions journal", MethodsSectionWriter.VenueNoun("Transactions", 1));
        Assert.Equal("2 articles in transactions journals", MethodsSectionWriter.VenueNoun("Transactions", 2));
        Assert.Equal("1 journal article", MethodsSectionWriter.VenueNoun("Journals", 1));
        Assert.Equal("3 conference papers", MethodsSectionWriter.VenueNoun("Proceedings", 3));
        Assert.Equal("1 book chapter", MethodsSectionWriter.VenueNoun(ApaCitationBuilder.BookChapters, 1));
        Assert.Equal("0 preprints", MethodsSectionWriter.VenueNoun("Preprints", 0));
        Assert.Equal("1 record of another or unknown venue type", MethodsSectionWriter.VenueNoun("Other", 1));
    }
}
