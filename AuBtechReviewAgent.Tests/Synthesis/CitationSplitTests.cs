using System.Text.RegularExpressions;
using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #742: run 866a897b lost its discussion and conclusion to the rule on references per sentence on every try. The
/// send-back now names every sentence that breaks the rule, and a sentence still over it on the last try is split in code
/// at its clauses; one that cannot be split is kept and noted, never the cause of a lost section. In a theme's
/// subsection it is left out instead (#1299).
/// </summary>
public class CitationSplitTests
{
    [Fact]
    public void TheRunsDiscussionSentenceIsSplitAtItsClause()
    {
        var notes = new List<string>();
        string text = ReviewWriter.SplitOverCited(
            "Safety needs layers [1]. Workflow-level safeguards confine unsafe behavior at the action-chain level [2, 12, 9], and orchestration-based redundancy addresses fault tolerance [16].",
            "the discussion", notes);

        Assert.Equal("Safety needs layers [1]. Workflow-level safeguards confine unsafe behavior at the action-chain level [2, 12, 9]. Orchestration-based redundancy addresses fault tolerance [16].", text);
        Assert.Null(ReviewWriter.CitationLoadProblem(text));
        Assert.StartsWith("In the discussion, a sentence that cited 4 references was split in code at its clauses", Assert.Single(notes));
    }

    [Fact]
    public void AContrastKeepsItsMeaningAndASemicolonSplitsToo()
    {
        var notes = new List<string>();
        Assert.Equal("Agents log every call [1, 2]. By contrast, audits replay only failures [3, 4].",
            ReviewWriter.SplitOverCited("Agents log every call [1, 2], whereas audits replay only failures [3, 4].", "the limitations", notes));
        Assert.Equal("Agents log every call [1, 2]. Audits replay only failures [3, 4].",
            ReviewWriter.SplitOverCited("Agents log every call [1, 2]; audits replay only failures [3, 4].", "the limitations", notes));
    }

    [Fact]
    public void TwoContrastClausesDoNotBothOpenWithByContrast()
    {
        // Tasarsu run 8ae1e09d (issue #1438): two "By contrast" sentences in a row, the first no contrast at all.
        var notes = new List<string>();
        Assert.Equal("Combinatorial optimization evaluations emphasize optimality gaps and runtime [1, 2]. " +
                     "LLM-driven evolutionary search bridges combinatorial optimization and program synthesis [3, 4]. " +
                     "Code synthesis relies on pass rates and compilation success [5, 6].",
            ReviewWriter.SplitOverCited("Combinatorial optimization evaluations emphasize optimality gaps and runtime [1, 2], while LLM-driven evolutionary search " +
                                        "bridges combinatorial optimization and program synthesis [3, 4], while code synthesis relies on pass rates and compilation success [5, 6].",
                "the discussion", notes));
    }

    [Fact]
    public void ClausesAreJoinedBackWhereTheRuleAllows()
    {
        var notes = new List<string>();
        Assert.Equal("Agents log calls [1], and audits replay them [2]. Loops recover from faults [3, 4].",
            ReviewWriter.SplitOverCited("Agents log calls [1], and audits replay them [2], and loops recover from faults [3, 4].", "the discussion", notes));
    }

    [Fact]
    public void TheLastItemOfAListIsNotSplitOffAsASentence()
    {
        var notes = new List<string>();
        const string Kozak = "Growers were uncertain about high infrastructure costs [1], established habits [2], and working time and range [3], with dairy farmers the most likely purchasers [4].";

        Assert.Equal(Kozak, ReviewWriter.SplitOverCited(Kozak, "answer 2", notes));
        Assert.Contains("could not be split at its clauses, so it was kept", Assert.Single(notes));
    }

    [Fact]
    public void AListOfMarkersOrAnOverCitedClauseIsKeptWithANote()
    {
        var notes = new List<string>();
        const string List = "The excluded records are [4], [6], [13], and [14].";
        const string OneClause = "Agents log their tool calls [1, 2, 3, 4].";

        Assert.Equal(List, ReviewWriter.SplitOverCited(List, "the limitations", notes));
        Assert.Equal(OneClause, ReviewWriter.SplitOverCited(OneClause, "the conclusion", notes));
        Assert.All(notes, n => Assert.Contains("could not be split at its clauses, so it was kept", n));
        Assert.Equal(2, notes.Count);
        Assert.Equal("Logs help [1]. Loops recover [5].", ReviewWriter.SplitOverCited($"Logs help [1]. {OneClause} Loops recover [5].", "the subsection", notes, dropUnsplit: true));
        Assert.Contains("could not be split at its clauses, so it was left out", notes[^1]);
        notes.RemoveAt(notes.Count - 1);
        FsFuzz.Check(nameof(AListOfMarkersOrAnOverCitedClauseIsKeptWithANote), LedgerGen.CitedTexts, t =>
        {
            string text = CitationValidator.ValidateAndStrip(t.Text, t.References, "field").CleanedText;
            var log = new List<string>();
            string split = ReviewWriter.SplitOverCited(text, "the discussion", log);
            static IEnumerable<string> Markers(string s) => Regex.Matches(s, @"\[[^\]]*\]").Select(m => m.Value);
            Assert.Equal(Markers(text), Markers(split));
            Assert.Equal(log.Count(n => n.Contains("so it was kept", StringComparison.Ordinal)), ReviewWriter.OverCitedSentences(split).Count);
            Assert.Equal(ReviewWriter.OverCitedSentences(text).Count, log.Count);
        }, 1000, t => t.ToString());
    }

    [Fact]
    public void ATextWithinTheRuleIsLeftAsItIs()
    {
        var notes = new List<string>();
        const string Text = "Agents log calls [1, 2, 3], and audits replay them [1].";
        Assert.Equal(Text, ReviewWriter.SplitOverCited(Text, "the discussion", notes));
        Assert.Empty(notes);
    }

    [Fact]
    public void TheSendBackNamesEverySentenceThatBreaksTheRule()
    {
        string problem = ReviewWriter.CitationLoadProblem("Logs help [1, 2, 3, 4]. Audits help [5]. Replays help [1, 2, 3, 5]. Loops help [2, 3, 4, 5].")!;
        Assert.Contains("the sentence \"Logs help [1, 2, 3, 4].\" cites 4 references", problem);
        Assert.Contains("3 sentences break this rule; the others are \"Replays help [1, 2, 3, 5].\" (4 references); \"Loops help [2, 3, 4, 5].\" (4 references).", problem);
    }

    [Fact]
    public void TheClosingCanLeaveTheRuleToItsSoftCheck()
    {
        Assert.NotNull(ReviewWriter.ClosingProblem("The evidence rests on surveys [1, 2, 3, 4].", "Teams should log calls.", "Trials are missing.", "Logging matters.", "", 4));
        Assert.Null(ReviewWriter.ClosingProblem("The evidence rests on surveys [1, 2, 3, 4].", "Teams should log calls.", "Trials are missing.", "Logging matters.", "", 4, checkLoad: false));
    }
}
