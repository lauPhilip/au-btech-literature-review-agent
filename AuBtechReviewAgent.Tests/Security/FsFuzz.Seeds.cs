using System.Collections.Generic;

namespace AuBtechReviewAgent.Tests;

public static partial class FsFuzz
{
    /// <summary>
    /// One answer of each source, in the shapes the stored-answer tests of <c>Sources/</c> pin (issues #469, #470, #151).
    /// A real archive's <c>SourceResponses/</c> was not at hand, so these are written from the documented formats. Each is
    /// what a mutation starts from, and what a failing case shrinks back to.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> SeedResponses { get; } = new Dictionary<string, string[]>
    {
        ["arxiv"] = new[]
        {
            """
            <feed xmlns="http://www.w3.org/2005/Atom" xmlns:arxiv="http://arxiv.org/schemas/atom">
              <entry>
                <id>http://arxiv.org/abs/2407.00334v2</id>
                <title>Serious play in
              engineering education</title>
                <summary>A study.</summary>
                <published>2024-07-01T00:00:00Z</published>
                <author><name>Ana Lopes</name></author><author><name>Ben Ng</name></author>
                <arxiv:journal_ref>Applied Sciences, Volume 14, Issue 2</arxiv:journal_ref>
                <arxiv:doi>10.3390/app14020123</arxiv:doi>
              </entry>
              <entry>
                <id>http://arxiv.org/abs/2407.00335v1</id>
                <title>A preprint</title>
                <summary>Another study.</summary>
                <published>2024-07-01T00:00:00Z</published>
                <author><name>Cy Dahl</name></author>
              </entry>
            </feed>
            """,
        },
        ["openalex"] = new[]
        {
            """
            {"meta":{"count":2},"results":[{
              "id":"https://openalex.org/W4390000001","doi":"https://doi.org/10.3390/fi16010001","display_name":"Agentic loops in practice",
              "publication_year":2024,"cited_by_count":12,
              "authorships":[{"author":{"display_name":"Jane Doe"}},{"author":{"display_name":"Kim Lee"}}],
              "primary_location":{"source":{"display_name":"Future Internet","type":"journal"}},
              "best_oa_location":{"pdf_url":"https://www.mdpi.com/fi16010001.pdf"},
              "abstract_inverted_index":{"loops":[1],"Agent":[0],"recover.":[2]}
            },{
              "id":"https://openalex.org/W4390000002","doi":null,"display_name":"A preprint","publication_year":2025,
              "primary_location":{"source":{"display_name":"arXiv (Cornell University)","type":"repository"}},"best_oa_location":null
            }]}
            """,
        },
        ["crossref"] = new[]
        {
            """
            {"status":"ok","message":{"items":[{
              "DOI":"10.1016/J.EPSR.2025.109876","title":["Grid agents"],"type":"journal-article",
              "author":[{"given":"Jane","family":"Doe"}],"container-title":["Electric Power Systems Research"],
              "issued":{"date-parts":[[2025,3]]},"is-referenced-by-count":4,
              "abstract":"<jats:title>Abstract</jats:title><jats:p>Agents &amp; grids work well. &lt;span&gt;x&lt;/span&gt;</jats:p>",
              "URL":"https://doi.org/10.1016/j.epsr.2025.109876",
              "link":[{"URL":"https://example.org/tdm.xml","content-type":"text/xml","content-version":"vor"},
                      {"URL":"https://example.org/paper.pdf","content-type":"application/pdf","content-version":"vor"}]
            },{"DOI":"10.1/x","title":["Posted"],"type":"posted-content","issued":{"date-parts":[[null]]}}]}}
            """,
        },
        ["semanticscholar"] = new[]
        {
            """
            {"total":2,"data":[
              {"paperId":"abc123","title":"Agent governance","abstract":"We audit agents.","year":2025,"venue":"","citationCount":3,
               "authors":[{"name":"Ola Nordmann"}],"externalIds":{"ArXiv":"2501.01234"},"url":"https://www.semanticscholar.org/paper/abc123",
               "openAccessPdf":{"url":"https://arxiv.org/pdf/2501.01234"}},
              {"paperId":"def456","title":"Agent memory","abstract":null,"year":null,"venue":"ICSE",
               "authors":[],"externalIds":{"DOI":"10.1145/1234567"},"openAccessPdf":null}
            ]}
            """,
        },
        ["ieee"] = new[]
        {
            """
            {"total_records":2,"articles":[
              {"article_number":"10890123","title":"Agents on the grid","abstract":"We study agents.","publication_title":"IEEE Access",
               "publication_year":2025,"doi":"10.1109/ACCESS.2025.1","html_url":"https://ieeexplore.ieee.org/document/10890123",
               "authors":{"authors":[{"full_name":"Ola Nordmann","author_order":1},{"full_name":"Kim Lee","author_order":2}]}},
              {"article_number":"10890124","title":"No year","publication_date":"12-15 Nov. 2025","authors":{"authors":[]}}
            ]}
            """,
        },
        ["scopus"] = new[]
        {
            """
            {"search-results":{"opensearch:totalResults":"2","entry":[
              {"dc:identifier":"SCOPUS_ID:105055666438","dc:title":"SMARF: A semantic memory compression framework","dc:creator":"Liu J.",
               "prism:publicationName":"Reliability Engineering and System Safety","prism:coverDate":"2027-03-01",
               "prism:doi":"10.1016/j.ress.2026.113770","subtypeDescription":"Article","dc:description":"An abstract."},
              {"dc:identifier":"SCOPUS_ID:2","dc:title":"Older work","dc:creator":"Ab C.","prism:coverDate":"2024-05-01",
               "author":[{"authname":"Ab C.","surname":"Ab","given-name":"Carla"},{"authname":"De F.","surname":"De","given-name":"Finn"}]},
              {"error":"Result set was empty"}
            ]}}
            """,
        },
    };
}
