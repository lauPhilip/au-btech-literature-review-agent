using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Answers of the sources that FsCheck (issue #816, see <see cref="SourceParserFuzzTests"/>) shrank to the smallest case
/// that failed, each kept as an ordinary test: an address that is not a web address is dropped from the record, and a
/// field of the wrong type or a number that is not a whole number is read as missing, so the rest of the answer is kept.
/// </summary>
public class HostileAnswerTests
{
    private static readonly DateTime SearchDay = new(2026, 12, 2);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("file:///etc/passwd")]
    [InlineData("//evil.example/x")]
    [InlineData("http:/x.example")]
    [InlineData("")]
    public void OpenAlexDropsAPdfAddressThatIsNotAWebAddress(string address)
    {
        string json = $$$"""{"results":[{"id":"https://openalex.org/W1","display_name":"T","best_oa_location":{"pdf_url":"{{{address}}}"}}]}""";

        var paper = Assert.Single(OpenAlexSource.ParseWorks(json));

        Assert.Null(paper.PdfUrl);
        Assert.Equal("https://openalex.org/W1", paper.Url);
    }

    [Fact]
    public void OpenAlexKeepsARecordWhoseFieldsAreOfTheWrongType()
    {
        // A year with a fraction, a count too big for an int, an author that is null, an abstract position that is not whole, a lone surrogate.
        const string json = """
        {"results":[null,{"id":"https://openalex.org/W1","display_name":"\ud800","publication_year":1.5,"cited_by_count":9223372036854775808,
          "authorships":[null,{"author":null},{"author":{"display_name":"Kim Lee"}}],
          "abstract_inverted_index":{"one":[0],"two":[1.5],"\ud800":[2]}}]}
        """;

        var paper = Assert.Single(OpenAlexSource.ParseWorks(json));

        Assert.Equal("", paper.Title);
        Assert.Equal("Published: ", paper.PublishedDate);
        Assert.Null(paper.CitedByCount);
        Assert.Equal(new[] { "Kim Lee" }, paper.Authors);
        Assert.Equal("one", paper.Abstract.Trim());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[{\"results\":[]}]")]
    [InlineData("\"results\"")]
    [InlineData("null")]
    public void OpenAlexReadsAnAnswerThatIsNotAnObjectAsNoRecords(string json)
    {
        Assert.Empty(OpenAlexSource.ParseWorks(json));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData("//evil.example/x")]
    [InlineData("http:/x.example")]
    [InlineData("x")]
    public void CrossrefFallsBackToTheDoiLinkAndDropsAPdfAddressThatIsNotAWebAddress(string address)
    {
        string json = $$$"""
        {"message":{"items":[{"DOI":"10.1/x","title":["T"],"URL":"{{{address}}}",
          "link":[{"URL":"{{{address}}}","content-type":"application/pdf","content-version":"vor"}]}]}}
        """;

        var paper = Assert.Single(CrossrefSource.Parse(json));

        Assert.Equal("https://doi.org/10.1/x", paper.Url);
        Assert.Null(paper.PdfUrl);
    }

    [Fact]
    public void CrossrefKeepsARecordWhoseFieldsAreOfTheWrongType()
    {
        const string json = """
        {"message":{"items":[7,{"DOI":"10.1/x","title":[null],"issued":{"date-parts":[[1e999]]},"is-referenced-by-count":1.5,
          "author":[null,{"given":"Ola","family":"\ud800"}],"container-title":[{}],"abstract":5}]}}
        """;

        var paper = Assert.Single(CrossrefSource.Parse(json));

        Assert.Equal("", paper.Title);
        Assert.Equal("Published: ", paper.PublishedDate);
        Assert.Null(paper.CitedByCount);
        Assert.Equal(new[] { "Ola" }, paper.Authors);
        Assert.Empty(CrossrefSource.Parse("[]"));
        Assert.Empty(CrossrefSource.Parse("""{"message":[]}"""));
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,x")]
    [InlineData("file:///etc/passwd")]
    [InlineData("//evil.example/x")]
    [InlineData("https:")]
    public void SemanticScholarFallsBackToItsOwnPageAndDropsAPdfAddressThatIsNotAWebAddress(string address)
    {
        string json = $$$"""{"data":[{"paperId":"abc","url":"{{{address}}}","openAccessPdf":{"url":"{{{address}}}"}}]}""";

        var paper = Assert.Single(SemanticScholarSource.Parse(json));

        Assert.Equal("https://www.semanticscholar.org/paper/abc", paper.Url);
        Assert.Null(paper.PdfUrl);
    }

    [Fact]
    public void SemanticScholarKeepsARecordWhoseFieldsAreOfTheWrongType()
    {
        const string json = """
        {"data":[[],{"paperId":"abc","title":"\ud800","year":1.5,"citationCount":-3,"authors":[1,{"name":"Ola"}],"externalIds":{"DOI":5,"ArXiv":null}}]}
        """;

        var paper = Assert.Single(SemanticScholarSource.Parse(json));

        Assert.Equal("", paper.Title);
        Assert.Equal("Published: ", paper.PublishedDate);
        Assert.Null(paper.CitedByCount);
        Assert.Equal(new[] { "Ola" }, paper.Authors);
        Assert.Null(paper.Doi);
        Assert.Empty(SemanticScholarSource.Parse("[]"));
    }
}
