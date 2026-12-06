// Issue #1017: stock phrases from the Wikipedia guide "Signs of AI writing" (CC BY-SA) are found in a sentence, sent back once
// and then kept; plain academic prose and quoted text pass.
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

    private static ReviewEvidence Evidence() => new()
    {
        Sources = Enumerable.Range(1, 3).Select(r => new EvidenceSource { Reference = r, ReferenceLine = $"Author {r} (2025). Study {r}." }).ToList(),
        Themes = new[] { new EvidenceTheme { Id = "T1", Name = "Recovery", Sources = new[] { 1, 2, 3 } } },
        BaseFacts = "3 studies.",
    };

    private const string Stock = "Retries recover tool failures in two pipelines [1, 2], highlighting the importance of checks. A third pipeline adds a supervisor [3].";
    private const string Plain = "Retries recover tool failures in two pipelines [1, 2]. A third pipeline adds a supervisor that checks each step [3].";

    [Fact]
    public async Task AThemeWithAStockPhraseIsSentBackOnce()
    {
        var evidence = Evidence();
        var model = new FakeChatService()
            .Returns($$"""{"heading":"Recovery","text":"{{Stock}}"}""")
            .Returns($$"""{"heading":"Recovery","text":"{{Plain}}"}""");

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "Map recovery", evidence, evidence.Themes[0], 1, referenceCount: 3);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains(ReviewWriter.StockPhraseRule, model.Prompts[0]);
        Assert.Contains("ends on a clause (\"highlighting ...\")", model.Prompts[1]);
        Assert.Equal(Plain, section!.Text);
        Assert.DoesNotContain(coverage.WritingNotes ?? new(), n => n.Contains("kept although"));
    }

    [Fact]
    public async Task AThemeThatKeepsItIsKeptWithANoteOnFile()
    {
        var evidence = Evidence();
        var model = new FakeChatService()
            .Returns($$"""{"heading":"Recovery","text":"{{Stock}}"}""")
            .Returns($$"""{"heading":"Recovery","text":"{{Stock}}"}""");

        var (section, coverage) = await ReviewWriter.WriteThemeAsync(model, WritingProfile.Systematic, "Map recovery", evidence, evidence.Themes[0], 1, referenceCount: 3);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Equal(Stock, section!.Text);
        Assert.Contains(coverage.WritingNotes!, n => n.StartsWith("The subsection was kept although a sentence still uses a stock phrase"));
    }

    [Fact]
    public async Task TheDiscussionIsSentBackOnceAndThenKeptWithAWarning()
    {
        var sections = new List<SynthesisSection> { new() { Field = "synthesis-1", Heading = "Recovery", Text = Plain } };
        const string Pivotal = "Retries play a pivotal part in recovery [1, 2].";
        var model = new FakeChatService().Returns($$"""{"text":"{{Pivotal}}"}""").Returns($$"""{"text":"{{Pivotal}}"}""");
        var warnings = new List<string>();

        string discussion = await ReviewWriter.WriteDiscussionAsync(model, WritingProfile.Systematic, "recovery", "Map recovery", sections, Evidence(), 3, warnings.Add);

        Assert.Equal(2, model.Prompts.Count);
        Assert.Contains(ReviewWriter.StockPhraseRule, model.Prompts[0]);
        Assert.Contains("uses \"pivotal\"", model.Prompts[1]);
        Assert.Equal(Pivotal, discussion);
        Assert.Contains(warnings, w => w.StartsWith("The discussion was kept although a sentence still uses a stock phrase"));
    }
}
