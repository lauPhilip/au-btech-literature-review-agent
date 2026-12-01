using System.Xml;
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

    // Found by the #816 fuzzing, outside the record parsers: a referenced work that is not a string threw, and the
    // chaining of that paper was lost.
    [Theory]
    [InlineData("{\"id\":\"https://openalex.org/W1\",\"referenced_works\":[1,\"https://openalex.org/W2\",null,{}]}", "W1", "W2")]
    [InlineData("{\"id\":7,\"referenced_works\":\"W2\"}", "", "")]
    [InlineData("[]", "", "")]
    public void OpenAlexChainingReadsAReferencedWorkThatIsNotAStringAsMissing(string json, string id, string referenced)
    {
        var work = OpenAlexSource.ParseWork(json, 10);
        Assert.Equal(id, work.Id);
        Assert.Equal(referenced.Length == 0 ? Array.Empty<string>() : new[] { referenced }, work.Referenced);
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

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("//evil.example/x")]
    [InlineData("mailto:a@b.example")]
    public void IeeeDropsAnArticleAddressThatIsNotAWebAddress(string address)
    {
        string json = $$$"""{"articles":[{"article_number":"1","title":"T","html_url":"{{{address}}}"}]}""";

        Assert.Null(Assert.Single(IeeeXploreSource.Parse(json)).Url);
    }

    [Fact]
    public void IeeeKeepsAnArticleWhoseFieldsAreOfTheWrongType()
    {
        // A number for the article number, the year as a fraction, a title that is a list, an author that is null, a lone surrogate.
        const string json = """
        {"articles":[null,{"article_number":10890123,"title":[],"abstract":7,"publication_title":null,"publication_year":1.5,"doi":3,
          "html_url":false,"authors":{"authors":[null,{"full_name":5},{"full_name":"\ud800"},{"full_name":"Kim Lee"}]}}]}
        """;

        var paper = Assert.Single(IeeeXploreSource.Parse(json));

        Assert.Equal("IEEE_10890123", paper.Id);
        Assert.Equal("Untitled Document", paper.Title);
        Assert.Equal("IEEE Publication", paper.JournalSource);
        Assert.Equal("Published: 1.5", paper.PublishedDate);
        Assert.Null(paper.Doi);
        Assert.Equal(new[] { "Unknown Author", "", "Kim Lee" }, paper.Authors);
        Assert.Empty(IeeeXploreSource.Parse("[]"));
    }

    [Fact]
    public void ScopusKeepsAnEntryWhoseFieldsAreOfTheWrongType()
    {
        const string json = """
        {"search-results":{"entry":[3,null,{"dc:identifier":"SCOPUS_ID:1","dc:title":["T"],"dc:description":42,"dc:creator":7,
          "author":[null,{"surname":"\ud800"}],"prism:coverDate":20250101,"prism:doi":{}},
          {"dc:identifier":"SCOPUS_ID:2","subtypeDescription":{}}]}}
        """;

        var papers = ElsevierSource.Parse(json, SearchDay);

        Assert.Equal(2, papers.Count);
        Assert.Equal("Untitled Document", papers[0].Title);
        Assert.Equal("No abstract metadata available.", papers[0].Abstract);
        Assert.Equal("Published: N/A", papers[0].PublishedDate);
        Assert.Equal("Document Classification: ", papers[1].Abstract);
        Assert.Empty(ElsevierSource.Parse("[]", SearchDay));
        Assert.Empty(ElsevierSource.Parse("""{"search-results":[]}""", SearchDay));
    }

    private static List<AcademicPaper> Arxiv(string xml)
    {
        var papers = new List<AcademicPaper>();
        ArxivSource.ParseInto(xml, papers);
        return papers;
    }

    [Theory]
    [InlineData("<!DOCTYPE feed>", "")]
    [InlineData("<!DOCTYPE feed [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>", "&x;")]
    [InlineData("<!DOCTYPE feed [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">]>", "&b;")]
    [InlineData("<!DOCTYPE feed [<!ENTITY % p SYSTEM \"http://127.0.0.1:9/x.dtd\"> %p;]>", "")]
    public void ArxivRefusesADocumentTypeDeclarationAndReadsNoEntity(string doctype, string use)
    {
        string feed = $"""<?xml version="1.0"?>{doctype}<feed xmlns="http://www.w3.org/2005/Atom"><entry><id>http://arxiv.org/abs/2407.00334v2</id><title>T{use}</title></entry></feed>""";
        var papers = new List<AcademicPaper>();

        Assert.Throws<XmlException>(() => ArxivSource.ParseInto(feed, papers));

        Assert.Empty(papers);
    }

    [Fact]
    public void ArxivReadsCdataAndCharacterReferencesAsText()
    {
        const string feed = """
            <feed xmlns="http://www.w3.org/2005/Atom"><entry><id>http://arxiv.org/abs/2407.00334v2</id>
            <title><![CDATA[<b>T</b> & more]]></title><summary>a &#x26; b &lt;i&gt;</summary></entry></feed>
            """;

        var paper = Assert.Single(Arxiv(feed));

        Assert.Equal("<b>T</b> & more", paper.Title);
        Assert.Equal("a & b <i>", paper.Abstract);
        Assert.Equal("https://arxiv.org/abs/2407.00334v2", paper.Url);
    }
}
