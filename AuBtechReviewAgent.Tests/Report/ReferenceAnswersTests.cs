using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>The answers of Crossref, OpenAlex and arXiv, in the shapes their APIs document, read into reference parts.</summary>
public class ReferenceAnswersTests
{
    internal const string CrossrefJson = """
        {"status":"ok","message-type":"work","message":{"DOI":"10.1145/3796507","type":"journal-article",
         "title":["Large Language Model-Based Agents for Software Engineering: A Survey"],
         "author":[{"given":"Junwei","family":"Liu","sequence":"first"},{"given":"Kaixin","family":"Wang","sequence":"additional"},{"name":"SE Agents Consortium","sequence":"additional"}],
         "container-title":["ACM Transactions on Software Engineering and Methodology"],"ISSN":["1049-331X","1557-7392"],"volume":"35","issue":"2","page":"1-79","publisher":"Association for Computing Machinery (ACM)"}}
        """;

    internal const string OpenAlexPublishedJson = """
        {"id":"https://openalex.org/W2","doi":"https://doi.org/10.1007/s13042-024-02236-x","title":"Exploiting knowledge graphs for fault diagnosis","type":"article",
         "authorships":[{"author":{"display_name":"Ola Nordmann"}}],
         "primary_location":{"source":{"display_name":"International Journal of Machine Learning and Cybernetics","type":"journal"}},
         "biblio":{"volume":"15","issue":"11","first_page":"5279","last_page":"5290"}}
        """;

    internal const string OpenAlexJson = """
        {"id":"https://openalex.org/W7160705205","title":"AGENTIC AI FRAMEWORKS FOR AUTONOMOUS AUTOMOTIVE SOFTWARE VALIDATION","type":"article",
         "authorships":[{"author":{"display_name":"Abhishek Devgan"}}],
         "primary_location":{"source":{"display_name":"International Journal of Engineering Technology Research & Management","type":"journal","host_organization_name":"IJETRM","issn_l":"24567779","issn":["2456-7779"]}},
         "biblio":{"volume":"9","issue":"5","first_page":"12","last_page":"30"}}
        """;

    internal const string ArxivXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <feed xmlns="http://www.w3.org/2005/Atom"><entry><id>http://arxiv.org/abs/2607.02703v1</id>
        <title>LLMoxie: Exploring Agentic AI for
          Scientific Software Development</title>
        <author><name>Landung Setiawan</name></author><author><name>Anant Mittal</name></author></entry></feed>
        """;

    [Fact]
    public void CrossrefGivesNamesFromTheirPartsAndTheJournalsVolumeIssueAndPages()
    {
        var a = ReferenceAnswers.FromCrossref(CrossrefJson)!;

        Assert.Equal(new[] { "Liu, Junwei", "Wang, Kaixin", "SE Agents Consortium" }, a.Authors);
        Assert.Equal("10.1145/3796507", a.Doi);
        Assert.Equal("ACM Transactions on Software Engineering and Methodology", a.Venue);
        Assert.Equal(("35", "2", "1–79"), (a.Details.Volume, a.Details.Issue, a.Details.Pages));
        Assert.Null(a.Details.Publisher); // printed for proceedings only
        Assert.Equal(new[] { "1049-331X", "1557-7392" }, a.Details.Issns);
        Assert.Equal("Liu, J., Wang, K., & SE Agents Consortium", ApaCitationBuilder.FormatAuthorList(a.Authors));
    }

    [Fact]
    public void CrossrefGivesThePublisherOfAProceedingsPaper()
    {
        string json = """{"message":{"type":"proceedings-article","title":["T"],"container-title":["2025 ASEW Proceedings"],"page":"421-424","publisher":"IEEE"}}""";

        Assert.Equal("IEEE", ReferenceAnswers.FromCrossref(json)!.Details.Publisher);
    }

    [Fact]
    public void OpenAlexGivesTheVenueAndTheBiblio()
    {
        var a = ReferenceAnswers.FromOpenAlex(OpenAlexJson)!;

        Assert.Equal(new[] { "Abhishek Devgan" }, a.Authors);
        Assert.False(a.StructuredNames);
        Assert.Null(a.Doi);
        Assert.Equal("10.1007/s13042-024-02236-x", ReferenceAnswers.FromOpenAlex(OpenAlexPublishedJson)!.Doi);
        Assert.Equal("International Journal of Engineering Technology Research & Management", a.Venue);
        Assert.Equal(("9", "5", "12–30"), (a.Details.Volume, a.Details.Issue, a.Details.Pages));
        Assert.Equal(new[] { "2456-7779" }, a.Details.Issns);
        Assert.Null(ReferenceAnswers.FromOpenAlex(OpenAlexPublishedJson)!.Details.Issns);
    }

    [Fact]
    public void ArxivGivesTheAuthorsAndTheNumber()
    {
        var a = ReferenceAnswers.FromArxiv(ArxivXml)!;

        Assert.Equal(new[] { "Landung Setiawan", "Anant Mittal" }, a.Authors);
        Assert.Equal("LLMoxie: Exploring Agentic AI for Scientific Software Development", a.Title);
        Assert.Equal("2607.02703", a.Details.ArxivId);
    }

    [Theory]
    [InlineData("Agent loops: a survey", "AGENT LOOPS: A SURVEY", true)]
    [InlineData("Large language model based agents for software engineering", "Large Language Model-Based Agents for Software Engineering: A Survey", true)]
    [InlineData("Agent loops", "Crop yields in wheat", false)]
    public void TitlesMatchWhenTheyNameTheSameWork(string a, string b, bool same) =>
        Assert.Equal(same, ReferenceAnswers.SameTitle(a, b));
}
