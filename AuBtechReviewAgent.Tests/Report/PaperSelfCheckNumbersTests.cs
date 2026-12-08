using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>A hand-built paper for the self-check tests: four included studies, two themes, two questions.</summary>
public static class SelfCheckPaper
{
    public static readonly List<PaperFact> Facts = new()
    {
        new("records identified", 40, "identif", "found", "retriev"),
        new("duplicates removed", 6, "duplicat"),
        new("records screened", 34, "screen"),
        new("studies included", 4, "includ", "retain"),
        new("records excluded", 30, "exclud"),
        new("themes", 2, "themes?"),
    };

    public static PaperCheckInput Input(string abstractText = "", string conclusion = "", string discussion = "", string? answer1 = null,
        string future = "", string implications = "", string theme1 = "Agents cut defects by 41% [1]. A second study agrees [2].", string limitations = "",
        bool answersInConclusion = false)
    {
        var parts = new List<PaperPart>
        {
            new("abstractItem", "Abstract", PaperPartKind.Abstract, abstractText),
            new("synthesis-1", "Theme: Defect reduction", PaperPartKind.Theme, theme1),
            new("synthesis-2", "Theme: Governance", PaperPartKind.Theme, "Audit logs support governance [3, 4]."),
            new("discussionItem", "Discussion", PaperPartKind.Discussion, discussion),
            new("researchAnswer1", "Answer to RQ1", PaperPartKind.Answer, answer1 ?? "Agents reduce defects [1]."),
            new("evidenceLimitationsItem", "Limitations of the evidence", PaperPartKind.Limitations, limitations),
            new("implicationsItem", "Implications", PaperPartKind.Implications, implications),
            new("futureResearchItem", "Future research", PaperPartKind.FutureResearch, future),
            new("conclusionItem", "Conclusion", PaperPartKind.Conclusion, conclusion),
        };
        return new PaperCheckInput
        {
            Parts = parts,
            Facts = new List<PaperFact>(Facts),
            Themes = new() { new("Defect reduction", new[] { 1, 2 }), new("Governance", new[] { 3, 4 }) },
            Questions = new() { new("RQ1", "Do agents reduce defects?", answer1 ?? "Agents reduce defects [1].") },
            Included = new() { 1, 2, 3, 4 },
            AnswersInConclusion = answersInConclusion,
        };
    }

    public static PaperCheck Check(PaperCheckInput input, string id) => PaperSelfCheck.Run(input).Checks.Single(c => c.Id == id);
}

/// <summary>Checks 1 and 5 of the self-check: the numbers of the abstract and conclusion, and the result figures.</summary>
public class PaperSelfCheckNumbersTests
{
    [Fact]
    public void AnAbstractWhoseCountsMatchTheRunPasses()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(
            "A search identified 40 records; after removing 6 duplicates, 34 records were screened and 4 were included. Synthesis produced 2 themes. One study cut defects by 41%."), "numbers");

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.Empty(check.Evidence);
    }

    private static List<SourceCountRow> Sources(int returnedB = 20) => new()
    {
        new("OpenAlex", 20, 4, 0, 0), new("Crossref", returnedB, 2, 0, 0),
    };

    [Fact]
    public void RecordsPerSourceThatAddUpToTheFlowDiagramPass()
    {
        var check = SelfCheckPaper.Check(new PaperCheckInput { Parts = SelfCheckPaper.Input().Parts, Facts = SelfCheckPaper.Facts, SourceCounts = Sources() }, "numbers");

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
        Assert.Contains("The records per source add up to the flow diagram.", check.Summary);
    }

    [Fact]
    public void RecordsPerSourceThatDoNotAddUpAreAFaultNamingTheColumn()
    {
        var i = SelfCheckPaper.Input();
        var check = SelfCheckPaper.Check(new PaperCheckInput { Parts = i.Parts, Facts = i.Facts, SourceCounts = Sources(returnedB: 17), Questions = i.Questions }, "numbers");

        Assert.Equal(CheckOutcome.Fault, check.Outcome);
        var e = Assert.Single(check.Evidence);
        Assert.Equal("Records per source", e.Part);
        Assert.Contains("add up to 37 records identified, but the run counts 40", e.Detail);
        Assert.Equal("The records per source do not add up to the flow diagram.", check.Summary);
    }

    [Fact]
    public void ASourceWithMoreRecordsRemovedThanReturnedIsAFault()
    {
        var i = SelfCheckPaper.Input();
        var rows = new List<SourceCountRow> { new("OpenAlex", 3, 4, 0, 0), new("Crossref", 37, 2, 0, 0) };
        var check = SelfCheckPaper.Check(new PaperCheckInput { Parts = i.Parts, Facts = i.Facts, SourceCounts = rows, Questions = i.Questions }, "numbers");

        Assert.Equal(CheckOutcome.Fault, check.Outcome);
        Assert.Contains(check.Evidence, e => e.Detail.Contains("OpenAlex has more records removed (4) than returned (3)"));
    }

    [Fact]
    public void ACountAttachedToTheWrongThingIsAFault()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input("The review included 34 studies."), "numbers");

        Assert.Equal(CheckOutcome.Fault, check.Outcome);
        var e = Assert.Single(check.Evidence);
        Assert.Equal("abstractItem", e.Field);
        Assert.Contains("34 is given as studies included", e.Detail);
        Assert.Contains("34 is the number of records screened", e.Detail);
    }

    [Fact]
    public void ANumberFoundNowhereInTheRunIsAFault()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(conclusion: "Agents cut defects by 77% across settings."), "numbers");

        Assert.Equal(CheckOutcome.Fault, check.Outcome);
        Assert.Contains("77 is neither", Assert.Single(check.Evidence).Detail);
    }

    [Fact]
    public void CountsInWordsYearsAndNamesAreReadCorrectly()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(
            "Since 2020, two themes emerged from studies of GPT-4 and ISO 26262 compliance, and four studies were included."), "numbers");

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
    }

    // Issue #800: "thirty-eight records" was read as 8, because a hyphen is a word boundary and the words stopped at twenty.
    // "twenty-one records" is the input FsCheck shrank to (#814).
    [Theory]
    [InlineData("A pilot search identified thirty-eight records.", "38")]
    [InlineData("Coding gave forty-six codes.", "46")]
    [InlineData("A pilot search identified eight records.", "8")]
    [InlineData("A pilot search identified twenty-one records.", "21")]
    [InlineData("Thirty eight records were found.", "38")]
    [InlineData("The search found one hundred and five studies.", "105")]
    [InlineData("The search found two thousand and forty records.", "2040")]
    public void ACountInWordsReadsAsItsWholeValue(string sentence, string value) =>
        Assert.Equal(value, Assert.Single(PaperSelfCheck.NumbersOf(sentence)).Value);

    // Issue #814: FsCheck shrank to "1,000 records", which the check read as the figure "1,000" and called no count of the run.
    [Fact]
    public void ACountWithAThousandsSeparatorReadsAsTheCount()
    {
        var count = Assert.Single(PaperSelfCheck.NumbersOf("A pilot search identified 1,000 records."));
        Assert.Equal(("1000", false), (count.Value, count.Figure));
        var decimalComma = Assert.Single(PaperSelfCheck.NumbersOf("The effect was 0,5 across studies."));
        Assert.Equal(("0,5", true), (decimalComma.Value, decimalComma.Figure));
    }

    [Fact]
    public void OneStudyIsProseAndNotACount() => Assert.Empty(PaperSelfCheck.NumbersOf("One study found fewer defects."));

    [Fact]
    public void ACountInHyphenatedWordsIsCheckedAsItsWholeValue()
    {
        Assert.Equal(CheckOutcome.Pass, SelfCheckPaper.Check(SelfCheckPaper.Input("A search identified forty records and thirty-four were screened."), "numbers").Outcome);

        var check = SelfCheckPaper.Check(SelfCheckPaper.Input("A pilot search identified thirty-eight records."), "numbers");
        Assert.Equal("38 is neither one of the run's counts nor a figure in the results.", Assert.Single(check.Evidence).Detail);
    }

    [Fact]
    public void AResultFigureInOneLaterPlaceAndTheAbstractPasses()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input("Defects fell by 41%.", answer1: "Agents cut defects by 41% [1]."), "figures");

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
    }

    [Fact]
    public void AResultFigureRepeatedOrInTheConclusionIsAFault()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input(answer1: "Agents cut defects by 41% [1].", discussion: "A 41% cut matters [1].",
            conclusion: "Defects fell by 41%, so agents help."), "figures");

        Assert.Equal(CheckOutcome.Fault, check.Outcome);
        var e = Assert.Single(check.Evidence);
        Assert.Equal("researchAnswer1", e.Field);
        Assert.Equal("Answer to RQ1, Conclusion", e.Part);
        Assert.Contains("Agents cut defects by 41%", e.Text);
        Assert.Equal("41% from the results appears again in: Discussion, Answer to RQ1 and Conclusion. Conclusion should use none.", e.Detail);
    }

    [Fact]
    public void ThePartOfAPartitiveIsNotReadAsWhatTheNounCounts()
    {
        var check = SelfCheckPaper.Check(SelfCheckPaper.Input("Full texts were read for 2 of the 4 full texts found."), "numbers");

        Assert.Equal(CheckOutcome.Pass, check.Outcome);
    }

    [Theory]
    // Run c65968f9: five of the ten included studies were read in full text, and the sentence says so (issue #938).
    [InlineData("Full text was read for five included studies.", CheckOutcome.Pass)]
    [InlineData("Full text was read for 5 included studies.", CheckOutcome.Pass)]
    // The words before the number name a count it is not, and so do the words after it: still a fault.
    [InlineData("Full text was read for 34 included studies.", CheckOutcome.Fault)]
    // Run b0c14cb0 (issue #1124): the 1 is the record that could not be screened, not one outside the year range.
    [InlineData("Of 40 records identified, 6 duplicates, 7 outside the year range and 1 unscreenable record were removed, and 34 were screened.", CheckOutcome.Pass)]
    [InlineData("Of 40 records identified, 6 duplicates, 7 outside the year range and 2 unscreenable records were removed, and 34 were screened.", CheckOutcome.Fault)]
    // The questions rated at each level of certainty are counts: three are moderate here, not two.
    [InlineData("The evidence is of moderate certainty for three questions and low for one.", CheckOutcome.Pass)]
    [InlineData("The evidence is of moderate certainty for two questions and low for one.", CheckOutcome.Fault)]
    // Run 28a57554 (issue #1155): the words after "Ten" stop at "two", and "studies" names the included count.
    [InlineData("Ten studies formed two themes.", CheckOutcome.Pass)]
    [InlineData("Five studies formed two themes.", CheckOutcome.Fault)]
    // Run 983144f1 (issue #1171): the number of studies read from abstracts is not the number included.
    [InlineData("It rests on ten sources read from abstracts.", CheckOutcome.Fault)]
    [InlineData("It rests on five sources read from their abstracts.", CheckOutcome.Pass)]
    [InlineData("Five studies were read in full.", CheckOutcome.Pass)]
    public void ACountNamedBeforeItsNumberIsReadAsThatCount(string sentence, string outcome)
    {
        var state = new ReviewState { Stats = new ReviewStats { OutsideDateRange = 7, ScreeningErrors = 1, Included = 10 }, ResearchQuestions = new() { "A?", "B?", "C?", "D?" } };
        var facts = new List<PaperFact>(SelfCheckPaper.Facts)
        {
            new("full texts read", 5, "full[- ]?texts?"),
            new("studies read from the abstract", 5, "abstracts?"),
        };
        facts.RemoveAll(f => f.Label == "studies included");
        facts.AddRange(SystematicSelfCheck.Facts(state).Where(f => f.Label is "records outside the year range" or "records that could not be screened" or "research questions" or "studies included"));
        var input = SelfCheckPaper.Input(sentence);
        var questions = new[] { "moderate", "moderate", "moderate", "low" }.Select((c, i) => new PaperQuestion($"RQ{i + 1}", state.ResearchQuestions[i], "", c)).ToList();
        var check = SelfCheckPaper.Check(new PaperCheckInput { Parts = input.Parts, Facts = facts, Questions = questions }, "numbers");

        Assert.Equal(outcome, check.Outcome);
    }

    [Fact]
    public void TheSummaryLineCountsEachOutcome()
    {
        Assert.Equal("8 checks passed, 2 notes, 1 fault", PaperSelfCheck.SummaryLine(8, 2, 1));
        Assert.Equal("1 check passed", PaperSelfCheck.SummaryLine(1, 0, 0));
    }
}
