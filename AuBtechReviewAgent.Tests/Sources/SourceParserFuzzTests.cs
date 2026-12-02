using System.Diagnostics;
using System.Text.Json;
using System.Xml;
using AuBtechReviewAgent;
using FsCheck;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Issue #816: the response parsers of the six sources, fed stored answers that FsCheck has mutated (wrong types, missing
/// and extra fields, huge numbers, odd addresses, lone surrogates, deep nesting, truncation, and for arXiv entities,
/// CDATA and a DTD). A mutated answer gives records or a declared error, in no case another exception or a hang, and no
/// record has an address that is not http(s) (rule 7 of AGENTS.md). The declared error of a JSON source is the
/// <see cref="JsonException"/> of an answer that is not JSON, or is nested too deep; the declared error of arXiv is the
/// <see cref="XmlException"/> of an answer that is not well-formed XML, or that declares a document type (an Atom feed
/// has none, and a declaration is how entity attacks are made).
/// </summary>
public class SourceParserFuzzTests
{
    private static readonly DateTime SearchDay = new(2026, 12, 2);
    private static readonly TimeSpan TooSlow = TimeSpan.FromSeconds(5);

    private static void Check(string format, Func<string, List<AcademicPaper>> parse, Func<string, bool>? refused = null, int cases = 1500)
    {
        FsFuzz.Check($"{format} parser", FsFuzz.Responses(format), c =>
        {
            var clock = Stopwatch.StartNew();
            List<AcademicPaper> papers;
            try { papers = parse(c.Body); }
            catch (Exception e) when (e is JsonException or XmlException) { return; }
            Assert.False(refused?.Invoke(c.Body) ?? false, "an answer that must be refused was read");
            Assert.True(clock.Elapsed < TooSlow, $"took {clock.Elapsed.TotalSeconds:0.0} s");
            foreach (var p in papers)
            {
                Assert.True(IsLink(p.Url), $"Url {Fuzz.Escape(p.Url ?? "")}");
                Assert.True(IsLink(p.PdfUrl), $"PdfUrl {Fuzz.Escape(p.PdfUrl ?? "")}");
            }
        }, cases, c => c.ToString());
    }

    private static bool IsLink(string? address) => string.IsNullOrEmpty(address) || PrismaReviewEngine.IsWebAddress(address);

    private static List<AcademicPaper> Arxiv(string xml)
    {
        var papers = new List<AcademicPaper>();
        ArxivSource.ParseInto(xml, papers);
        return papers;
    }

    [Theory]
    [InlineData("arxiv", 2)]
    [InlineData("openalex", 2)]
    [InlineData("crossref", 2)]
    [InlineData("semanticscholar", 2)]
    [InlineData("ieee", 2)]
    [InlineData("scopus", 2)]
    public void TheStoredAnswersAreReadWhole(string format, int records)
    {
        string body = FsFuzz.SeedResponses[format][0];
        var papers = format switch
        {
            "arxiv" => Arxiv(body),
            "openalex" => OpenAlexSource.ParseWorks(body),
            "crossref" => CrossrefSource.Parse(body),
            "semanticscholar" => SemanticScholarSource.Parse(body),
            "ieee" => IeeeXploreSource.Parse(body),
            _ => ElsevierSource.Parse(body, SearchDay),
        };
        Assert.Equal(records, papers.Count);
    }

    [Fact] public void ArxivGivesRecordsOrAnXmlErrorAndRefusesADocumentTypeDeclaration() => Check("arxiv", Arxiv, xml => xml.Contains("<!DOCTYPE"));
    [Fact] public void OpenAlexGivesRecordsOrAJsonError() => Check("openalex", OpenAlexSource.ParseWorks);
    [Fact] public void CrossrefGivesRecordsOrAJsonError() => Check("crossref", CrossrefSource.Parse);
    [Fact] public void SemanticScholarGivesRecordsOrAJsonError() => Check("semanticscholar", SemanticScholarSource.Parse);
    [Fact] public void IeeeGivesRecordsOrAJsonError() => Check("ieee", IeeeXploreSource.Parse);
    [Fact] public void ScienceDirectGivesRecordsOrAJsonError() => Check("scopus", json => ElsevierSource.Parse(json, SearchDay));
}
