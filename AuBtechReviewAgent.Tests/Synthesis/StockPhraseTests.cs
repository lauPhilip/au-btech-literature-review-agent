// Issue #1017: stock phrases from the Wikipedia guide "Signs of AI writing" (CC BY-SA) are found in a sentence; plain academic
// prose and quoted text pass.
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

public class StockPhraseTests
{
    [Theory]
    [InlineData("Two studies delve into tool failures [1, 2].", "delve")]
    [InlineData("The results underscore the need for tests [1].", "underscore the")]
    [InlineData("Memory plays a pivotal part in recovery [2].", "pivotal")]
    [InlineData("The studies form a tapestry of methods [1, 2].", "tapestry")]
    [InlineData("The gains are a testament to the design [1].", "testament")]
    [InlineData("Two studies showcase supervisor checks [1, 2].", "showcase")]
    public void AStockWordIsAProblem(string sentence, string word)
    {
        string problem = ReviewWriter.StockPhraseProblem(sentence, "the subsection")!;
        Assert.StartsWith($"the subsection: \"{sentence}\" uses \"{word}\"", problem);
        Assert.Contains("a word language models overuse", problem);
    }

    [Fact]
    public void ATackedOnParticipleIsAProblem()
    {
        string problem = ReviewWriter.StockPhraseProblem("Two studies report recovery by retries, highlighting the importance of checks [1, 2].", "the discussion")!;
        Assert.Contains("ends on a clause (\"highlighting ...\")", problem);
    }

    [Fact]
    public void NotOnlyButIsAProblem()
    {
        string problem = ReviewWriter.StockPhraseProblem("Retries are not only cheap but also reliable [1].", "the subsection")!;
        Assert.Contains("\"not only ... but\"", problem);
    }

    [Theory]
    [InlineData("Two studies report that retries recovered 80% of failures [1, 2].")]
    [InlineData("The agreement measures how robust the decisions are to the prompt, not agreement between people.")]
    [InlineData("Highlighting errors in the interface reduced failures [1].")]
    [InlineData("Adoption varied, reflecting differences in firm size [3].")]
    [InlineData("Variable names with underscores were parsed as tokens [2].")]
    [InlineData("This is not a systematic review but a pilot search.")]
    [InlineData("One study calls memory \"a pivotal component\" of agents [1].")]
    public void PlainAcademicProseAndQuotesPass(string sentence) =>
        Assert.Null(ReviewWriter.StockPhraseProblem(sentence, "the subsection"));

    [Fact]
    public void TheRuleNamesTheWordsItBans()
    {
        Assert.Contains("\"delve\"", ReviewWriter.StockPhraseRule);
        Assert.Contains("highlighting the importance of", ReviewWriter.StockPhraseRule);
        Assert.Contains("not only ... but also", ReviewWriter.StockPhraseRule);
    }
}
