using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The APA 7 rules the audit of real runs c5ff8a41 and cce1c6e4 found broken: titles in capitals, preprints without
/// their number, proceedings without pages or publisher, volume, issue and pages from the enrichment, and titles that
/// end in a question mark.
/// </summary>
public class ApaReferenceRulesTests
{
    private static AcademicPaper Paper(string title, string venue, string? doi = null, string id = "OPENALEX_W1", List<string>? authors = null) =>
        new(id, title, "abstract", "Published: 2025", authors ?? new List<string> { "Abhishek Devgan" }, venue, doi);

    [Fact]
    public void ATitleInCapitalsBecomesSentenceCaseAndKeepsItsAcronyms()
    {
        var result = ApaCitationBuilder.Build(Paper("AGENTIC AI FRAMEWORKS FOR AUTONOMOUS AUTOMOTIVE SOFTWARE VALIDATION",
            "International Journal of Engineering Technology Research & Management", "10.5281/zenodo.20096249"));

        Assert.Contains("(2025). Agentic AI frameworks for autonomous automotive software validation. *International", result.Citation);
    }

    // Issue #567: run 289a0d3e mixed title case and sentence case in its reference list. Issue #1200: a title the source
    // wrote in sentence case keeps its capitals ("Java, Indonesia", "Mekong Delta"), and countries and nationalities keep
    // theirs in a title-case or capitals title.
    [Theory]
    [InlineData("Agentic AI Frameworks for Autonomous Enterprise Software Development Workflows", "Agentic AI frameworks for autonomous enterprise software development workflows")]
    [InlineData("Towards Multi-Agentic AI for automated software design and modelling: challenges and opportunities", "Towards Multi-Agentic AI for automated software design and modelling: Challenges and opportunities")]
    [InlineData("LLMoxie: exploring agentic AI with Python", "LLMoxie: Exploring agentic AI with Python")]
    [InlineData("ReAct Loops in GitHub Agents for 3D Scenes", "ReAct loops in GitHub agents for 3D scenes")]
    [InlineData("Multi-Agent Systems: A Survey", "Multi-agent systems: A survey")]
    [InlineData("The Electric Tractor Market in India", "The electric tractor market in India")]
    [InlineData("THE ELECTRIC TRACTOR MARKET IN INDIA", "The electric tractor market in India")]
    [InlineData("Groundwater use by smallholders in Java, Indonesia", "Groundwater use by smallholders in Java, Indonesia")]
    [InlineData("Farmers Facing Dutch Environmental Regulation", "Farmers facing Dutch environmental regulation")]
    [InlineData("Mobile Money in Sub-Saharan Africa", "Mobile money in sub-Saharan Africa")]
    [InlineData("Irrigation choices of rice farmers in the Mekong Delta", "Irrigation choices of rice farmers in the Mekong Delta")]
    public void ATitleIsSetInSentenceCase(string title, string expected) =>
        Assert.Equal(expected, ApaCitationBuilder.TitleAsGiven(title + "."));

    [Fact]
    public void ATitleInSentenceCaseAlreadyIsLeftAsItIs() =>
        Assert.Equal("Agent loops for safe orchestration", ApaCitationBuilder.TitleAsGiven("Agent loops for safe orchestration"));

    [Fact]
    public void ACapitalTitleStartsAgainAfterAColon() =>
        Assert.Equal("LLM agents: A survey of memory", ApaCitationBuilder.TitleAsGiven("LLM AGENTS: A SURVEY OF MEMORY"));

    [Fact]
    public void ATitleEndingInAQuestionMarkGetsNoFullStop()
    {
        var result = ApaCitationBuilder.Build(Paper("Do we still need people?", "Future Internet"));

        Assert.Contains("Do we still need people? *Future Internet*.", result.Citation);
    }

    [Fact]
    public void AJournalArticleGetsVolumeIssueAndPagesFromKnownDetails()
    {
        var known = new ReferenceDetails { Volume = "6", Issue = "1", Pages = "122–130" };

        var result = ApaCitationBuilder.Build(Paper("Agentic AI frameworks", "International Journal of AI", "10.63282/x"), known);

        Assert.Equal("Devgan, A. (2025). Agentic AI frameworks. *International Journal of AI*, *6*(1), 122–130. https://doi.org/10.63282/x", result.Citation);
        Assert.Equal("6", result.Details!.Volume);
    }

    // Issues #1160 and #1175: self-descriptions, leading zeros, a lone page beside an article number, issue ranges,
    // PNAS set as proceedings, a venue in lower case and a garbled ACL venue, from the benchmark reruns of 7 December.
    [Theory]
    [InlineData("IEEE Access", "13", null, null, "104512", "*IEEE Access*, *13*, Article 104512.")]
    [InlineData("International Journal of Scientific Research in Computer Science", "9", "5", "995", "CSEIT23564538",
        "*International Journal of Scientific Research in Computer Science*, *9*(5), Article CSEIT23564538.")]
    [InlineData("Phoenix International Multidisciplinary Research Journal ( Peer reviewed High Impact Journal )", "07", "01", "01-13", null,
        "*Phoenix International Multidisciplinary Research Journal*, *7*(1), 1–13.")]
    [InlineData("Proceedings of the National Academy of Sciences", "121", "9-10", "1-5", null,
        "*Proceedings of the National Academy of Sciences*, *121*(9–10), 1–5.")]
    [InlineData("neural information processing systems", null, null, null, null, "*Neural Information Processing Systems*.")]
    [InlineData("IEEE Transactions on Evolutionary Computation, 2022, \\url{https://ieeexplore.ieee.org/document/9919314}", "28", "2", null, null,
        "*IEEE Transactions on Evolutionary Computation*, *28*(2).")]
    [InlineData("Proceedings of the conference. Association for Computational Linguistics. Meeting", null, null, null, null,
        "In *Proceedings of the Annual Meeting of the Association for Computational Linguistics*.")]
    // Issue #1186 (Kozak 460d00ba): a meeting abstract is a conference item, and a page range that starts and ends on
    // the same page is one page.
    [InlineData("ECS Meeting Abstracts", null, null, "515-515", null, "In *ECS Meeting Abstracts* (p. 515).")]
    [InlineData("IEEE Access", "13", null, "515-515", null, "*IEEE Access*, *13*, 515.")]
    public void AJournalReferenceTidiesItsVenueAndNumbers(string venue, string? volume, string? issue, string? pages, string? article, string expected)
    {
        var result = ApaCitationBuilder.Build(Paper("Memory for agents", venue, "10.1109/ACCESS.2025.1"),
            new ReferenceDetails { Volume = volume, Issue = issue, Pages = pages, ArticleNumber = article });

        Assert.Contains("Memory for agents. " + expected + " https://doi.org/", result.Citation);
    }

    // Issue #1159: HTML entities and inline TeX from source metadata reached the references, A.1 and the .bib.
    [Theory]
    [InlineData("Science &amp; Engineering", "Science & Engineering")]
    [InlineData("Science &amp;amp; Engineering", "Science & Engineering")]
    [InlineData("$\\mathcal{B}$-coder: value-based learning", "B-coder: value-based learning")]
    [InlineData("Bounds in $O(n^{2})$ time for $\\alpha$-trees", "Bounds in O(n2) time for alpha-trees")]
    [InlineData("A price of $5 and $6", "A price of $5 and $6")]
    public void SourceTextLosesEntitiesAndInlineTex(string raw, string expected) =>
        Assert.Equal(expected, ApaCitationBuilder.SourceText(raw));

    [Fact]
    public void ATitleWithInlineTexPrintsAsPlainText()
    {
        var result = ApaCitationBuilder.Build(Paper("$\\mathcal{B}$-coder: Value-based deep reinforcement learning", "Journal of AI"));

        Assert.Contains("(2025). B-coder: Value-based deep reinforcement learning. *Journal of AI*.", result.Citation);
    }

    [Fact]
    public void AnArxivDoiKeepsTheRegistrysCase()
    {
        var result = ApaCitationBuilder.Build(Paper("Memory for agents", "", "10.48550/arxiv.2503.02800"));

        Assert.EndsWith("https://doi.org/10.48550/arXiv.2503.02800", result.Citation);
    }

    [Fact]
    public void AProceedingsPaperGetsItsPagesAndPublisher()
    {
        var result = ApaCitationBuilder.Build(Paper("Towards multi-agentic AI", "2025 40th IEEE/ACM International Conference on Automated Software Engineering Workshops (ASEW)",
            "10.1109/ASEW67777.2025.00063", authors: new List<string> { "Hoa Khanh Dam" }), new ReferenceDetails { Pages = "421–424", Publisher = "IEEE" });

        Assert.Equal("Dam, H. K. (2025). Towards multi-agentic AI. In *2025 40th IEEE/ACM International Conference on Automated Software Engineering Workshops (ASEW)* (pp. 421–424). IEEE. https://doi.org/10.1109/ASEW67777.2025.00063", result.Citation);
        Assert.Equal("Conferences", result.VenueType);
    }

    [Fact]
    public void AVenueThatRepeatsTheTitleIsABookThatStandsAlone()
    {
        string title = "Building AI Agents for Finance";
        var result = ApaCitationBuilder.Build(Paper(title, title));

        Assert.Equal("Devgan, A. (2025). *Building AI agents for finance*.", result.Citation);
    }

    [Fact]
    public void TheVenueStringStillGivesVolumeAndIssueAsDetails()
    {
        var result = ApaCitationBuilder.Build(Paper("Serious play", "Applied Sciences, Volume 14, Issue 2", id: "http://arxiv.org/abs/2407.00334v1"));

        Assert.Equal(("14", "2", "2407.00334"), (result.Details!.Volume, result.Details.Issue, result.Details.ArxivId));
    }

    [Theory]
    [InlineData("10.48550/arXiv.2607.02703", "2607.02703")]
    [InlineData("http://arxiv.org/abs/2607.02703v3", "2607.02703")]
    [InlineData("http://arxiv.org/abs/cs/0101001v1", "cs/0101001")]
    [InlineData("10.1145/3796507", null)]
    public void FindsTheArxivNumberWithoutItsVersion(string candidate, string? expected) =>
        Assert.Equal(expected, ReferenceDetails.ArxivIdOf(candidate));

    [Theory]
    [InlineData("Jun-wei Liu", "Liu, J.-W.")]
    [InlineData("Liu, Jun-wei", "Liu, J.-W.")]
    [InlineData("J.-P. Sartre", "Sartre, J.-P.")]
    public void AHyphenatedGivenNameKeepsItsHyphen(string raw, string expected) =>
        Assert.Equal(expected, ApaCitationBuilder.FormatAuthor(raw));
}
