using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The language edit in plain technical English (issue #599): the prompt's rules, the retry and what is kept.</summary>
public class LanguageEditorTests
{
    // 34 words and two citations: the kind of sentence the edit must split.
    private const string Long =
        "Crucially, it is worth noting that the agent loop frameworks that were examined in the included studies were found to recover from tool failures through supervisor checks [1] and to log every action for audit [2].";

    private const string Split =
        "The agent loop frameworks in the included studies recover from tool failures through supervisor checks [1]. They also log every action for audit [2].";

    private static string Words(int n) => "Agents " + string.Join(" ", Enumerable.Repeat("act", n - 1)) + " [1].";

    [Fact]
    public async Task ThePromptStatesTheRulesAndCallsItPlainTechnicalEnglish()
    {
        var chat = new FakeChatService().Returns(Split);
        await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", Long);

        string prompt = chat.Prompts[0];
        Assert.Contains("plain technical English, based on ASD-STE100", prompt);
        Assert.Contains("25 words or fewer", prompt);
        Assert.Contains("more than 30 words is a fault", prompt);
        Assert.Contains("at most 6 sentences", prompt);
        Assert.Contains("records were screened", prompt);
        Assert.Contains("at most 3 words in a row", prompt);
        Assert.Contains("never leave out articles", prompt);
        Assert.Contains("same key term", prompt);
        Assert.Contains("there is no list of approved words", prompt);
        Assert.DoesNotContain("compliant", prompt, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Never use the first person", prompt);
        Assert.DoesNotContain("\"we screened", prompt);
    }

    [Fact]
    public async Task AnEditThatSplitsTheLongSentenceIsKeptWithItsMeasurements()
    {
        var chat = new FakeChatService().Returns(Split);
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", Long);

        Assert.Equal(Split, text);
        Assert.True(delta.Applied);
        Assert.Single(chat.Prompts);
        Assert.Equal("language-edit-v6", delta.PromptVersion);
        Assert.Equal(new PlainEnglishMeasures(1, 34, 1, 1, 34), delta.Before);
        Assert.Equal(2, delta.After!.Sentences);
        Assert.Equal(0, delta.After.ShareOver25Words);
        Assert.Empty(delta.Flags!);
    }

    [Fact]
    public async Task AnEditWithASentenceOverThirtyWordsIsSentBackOnce()
    {
        var chat = new FakeChatService().Returns(Words(32)).Returns(Words(20));
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", Words(33));

        Assert.Equal(Words(20), text);
        Assert.True(delta.Applied);
        Assert.Equal(2, chat.Prompts.Count);
        Assert.Contains("YOUR FIRST EDIT HAD SENTENCES OF MORE THAN 30 WORDS", chat.Prompts[1]);
        Assert.Contains("(32 words)", chat.Prompts[1]);
        Assert.Equal("The first edit had 1 sentence over 30 words (32); it was sent back once. The second edit split them.", delta.Note);
    }

    [Fact]
    public async Task WhenTheSecondEditIsStillTooLongTheTextBeforeTheEditIsKept()
    {
        var chat = new FakeChatService().Returns(Words(32)).Returns(Words(31));
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Rationale", Words(33));

        Assert.Equal(Words(33), text);
        Assert.False(delta.Applied);
        Assert.Equal(Words(31), delta.RefinedText);
        Assert.EndsWith("The second edit still had 1 sentence over 30 words (31); the text before the edit was kept.", delta.Note);
        Assert.Contains(delta.Flags!, f => f.StartsWith("Sentence of 33 words (more than 30), as before the edit"));
    }

    [Fact]
    public async Task ASecondEditThatChangesACitationIsRefusedToo()
    {
        var chat = new FakeChatService().Returns(Words(32)).Returns(Words(28).Replace(" [1]", ""));
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", Words(33));

        Assert.Equal(Words(33), text);
        Assert.False(delta.Applied);
        Assert.Contains("Rewrite changed the inline [n] citations. The text before the edit was kept.", delta.Note);
    }

    [Fact]
    public async Task ANounClusterIsFlaggedButTheEditIsKept()
    {
        const string cluster = "The software defect prediction model accuracy improved [1].";
        var chat = new FakeChatService().Returns(cluster);
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", cluster);

        Assert.Equal(cluster, text);
        Assert.True(delta.Applied);
        Assert.Equal(new[] { "Noun cluster of 5 words: \"software defect prediction model accuracy\"." }, delta.Flags);
    }

    [Fact]
    public void ARewriteThatChangesAQuotationOrATechnicalNameIsRefused()
    {
        Assert.Equal("Rewrite changed a quotation.", LanguageEditor.CheckRewrite(
            "One guide calls it \"context rot\" [1].", "One guide calls it context decay [1]."));
        Assert.Null(LanguageEditor.CheckRewrite(
            "One guide calls it “context rot” [1].", "One guide names it \"context rot\" [1]."));
        Assert.Equal("Rewrite dropped or changed a technical name: AutoGen, LangChain.", LanguageEditor.CheckRewrite(
            "Agents built on AutoGen use LangChain [2].", "Agents built on a large model use a framework [2]."));
        Assert.Null(LanguageEditor.CheckRewrite(
            "Crucially, the PRISMA flow is followed [2].", "The review follows the PRISMA flow [2]."));

        // Issue #1180, the Kozak rerun 460d00ba: the edit dropped "a tension" and "reported" and widened the subject.
        Assert.StartsWith("Rewrite dropped a hedge or contrast word (2 before, 1 after)", LanguageEditor.CheckRewrite(
            "The results point to a tension between a reported willingness to pay a 14 percent premium and the cost of adoption.",
            "Farmers show a willingness to pay a 14 percent premium. They report that adoption costs more."));
        Assert.StartsWith("Rewrite added a word that widens a claim (all)", LanguageEditor.CheckRewrite(
            "Growers in the study may adopt robots when labour is scarce.", "All growers may adopt robots when labour is scarce."));
        Assert.Null(LanguageEditor.CheckRewrite(
            "Some studies suggest that supervisors recover faults.", "Some studies suggest supervisors can recover faults."));
    }

    // Issue #676: the edited abstract of run 8942b961 said "We removed 0 duplicates." The author is software.
    private const string Flow = "Duplicates were removed by DOI. Five records fell outside the year range. One record could not be screened.";

    [Fact]
    public async Task ASentenceTheEditPutsInTheFirstPersonIsPutBackAsItWas()
    {
        var chat = new FakeChatService().Returns("We removed duplicates by DOI. Five records fell outside the year range. We could not screen one record.");
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", Flow);

        Assert.Equal("Duplicates were removed by DOI. Five records fell outside the year range. One record could not be screened.", text);
        Assert.True(delta.Applied);
        Assert.StartsWith("The edit brought in the first person, which a text written by software does not use; 2 sentences were put back as before the edit:", delta.Note);
    }

    [Fact]
    public async Task AFirstPersonEditThatSplitsSentencesIsRefusedWhole()
    {
        var chat = new FakeChatService().Returns("We removed duplicates. We used the DOI. Five records fell outside the year range. One record could not be screened.");
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", Flow);

        Assert.Equal(Flow, text);
        Assert.False(delta.Applied);
        Assert.EndsWith("the text before the edit was kept.", delta.Note);
    }

    // Issue #949 (run 07eda61c): the edit split a list sentence, and the abstract counted its third pattern twice.
    private const string Listed = "The first theme suggests that three patterns may be dominant: layered governance with validation agents, gossip protocols with Byzantine fault tolerance, and formal resource preallocation.";
    private const string Separated = "The first theme suggests that three patterns may be dominant. Layered governance uses validation agents. Gossip protocols use Byzantine fault tolerance. Formal resource preallocation may also be dominant.";

    [Fact]
    public async Task AnEditThatSeparatesACountFromItsItemsIsRefusedAndTheTextBeforeTheEditIsKept()
    {
        var chat = new FakeChatService().Returns(Separated);
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", Listed);

        Assert.Contains("Never split a sentence that announces a count, such as \"three patterns: A, B and C\", from the items it counts", chat.Prompts[0]);
        Assert.Equal(Listed, text);
        Assert.False(delta.Applied);
        Assert.Equal(Separated, delta.RefinedText);
        Assert.StartsWith("Rewrite separated a count from the items it counts: \"The first theme suggests that three patterns may be dominant.\" announces three patterns but lists none of them", delta.Note);
    }

    [Fact]
    public async Task ASecondEditThatSeparatesACountIsRefusedAndAnEditThatKeepsItPasses()
    {
        string longList = Listed.Replace("formal resource preallocation", "formal resource preallocation for every delegated task in the system");
        var chat = new FakeChatService().Returns(longList).Returns(Separated);
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Abstract", longList);
        Assert.Equal(longList, text);
        Assert.Contains("every count with the items it counts", chat.Prompts[1]);
        Assert.EndsWith("where the text before the edit listed all 3 with it. The text before the edit was kept.", delta.Note);

        const string kept = "The first theme suggests three patterns may be dominant: layered governance with validation agents, gossip protocols with Byzantine fault tolerance, and formal resource preallocation.";
        var (edited, applied) = await LanguageEditor.RefineAcademicProseAsync(new FakeChatService().Returns(kept), "Abstract", Listed);
        Assert.Equal(kept, edited);
        Assert.True(applied.Applied);
    }

    // Issue #961 (run b0ead76c): the edit split one cited sentence into three and kept the citation on the last only; the
    // rationale's cited-only pass then dropped the first two, and the paper's first text opened "They solve this problem".
    private const string OneCited = "Belief-state planners for damaged robots treat fault diagnosis as a sequential decision problem and solve it with Monte Carlo tree search and an extended Kalman filter for belief-state estimation [1].";
    private const string CitedLast = "Belief-state planners for damaged robots treat fault diagnosis as a sequential decision. This is a hard problem. They solve this problem with Monte Carlo tree search and an extended Kalman filter for belief-state estimation [1].";

    [Fact]
    public async Task AnEditThatLeavesPartOfACitedSentenceWithoutItsCitationIsRefused()
    {
        var chat = new FakeChatService().Returns(CitedLast);
        var (text, delta) = await LanguageEditor.RefineAcademicProseAsync(chat, "Rationale", OneCited);

        Assert.Contains("When you split a sentence that has a citation marker, end every new sentence with that marker", chat.Prompts[0]);
        Assert.Equal(OneCited, text);
        Assert.False(delta.Applied);
        Assert.StartsWith("Rewrite left part of a cited sentence without its citation: \"Belief-state planners for damaged robots treat fault diagnosis as a sequential decision.\"", delta.Note);
        Assert.DoesNotContain("They solve", ReviewWriter.CitedSentencesOnly(text, out _));
    }

    [Fact]
    public void AnEditThatKeepsTheCitationOnEveryPartAndATextWithoutCitationsPass()
    {
        string everyPart = "Belief-state planners treat fault diagnosis as a sequential decision [1]. They solve it with Monte Carlo tree search and an extended Kalman filter for belief-state estimation [1].";
        Assert.Null(LanguageEditor.UncitedSplitProblem(OneCited, everyPart));
        Assert.Null(LanguageEditor.UncitedSplitProblem("Planners treat diagnosis as one long decision problem.", "Planners treat diagnosis as a decision. It is a long problem."));
        // An uncited gap that was already there may stay, and may stay uncited after the edit.
        string withGap = OneCited + " How such planners behave on real robots is not yet known.";
        Assert.Null(LanguageEditor.UncitedSplitProblem(withGap, everyPart + " How such planners behave on real robots is not yet known."));
    }

    [Fact]
    public void AFirstPersonTheTextAlreadyHadAndTheCountryUsAreLeftAlone()
    {
        Assert.Equal("We read the US studies.", LanguageEditor.WithoutAddedFirstPerson("We read US studies.", "We read the US studies.", out var note));
        Assert.Null(note);
    }
}
