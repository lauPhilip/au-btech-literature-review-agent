namespace AuBtechReviewAgent;

// The chart category and the platform of a paper, read from the prefix of its source id, for the systematic report and
// the multivocal review's formal references alike. SCHOLAR_ and RG_ ids are from runs made before OpenAlex; an id with
// no known prefix is from arXiv.
public partial class PrismaReviewEngine
{
    public static (string Category, string Platform) SourceOfPaper(string paperId) => paperId switch
    {
        _ when paperId.StartsWith("SCOPUS_ID:") => ("ScienceDirect", "Scopus API"),
        _ when paperId.StartsWith("IEEE_") => ("IEEE", "IEEE Xplore API"),
        _ when paperId.StartsWith("OPENALEX_") => ("OpenAlex", "OpenAlex API"),
        _ when paperId.StartsWith("S2_") => ("SemanticScholar", "Semantic Scholar API"),
        _ when paperId.StartsWith("CROSSREF_") => ("Crossref", "Crossref API"),
        _ when paperId.StartsWith("SCHOLAR_") => ("Scholar", "Google Scholar API"),
        _ when paperId.StartsWith("RG_") => ("ResearchGate", "ResearchGate API"),
        _ => ("Arxiv", "arXiv API"),
    };
}
