using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The peer-review filter decides from a record's metadata when it can (#1298), with records of the El-Attar and Tasarsu
/// benchmark runs on ceb7323: the arXiv copy of Bridges et al. (2023) with its journal_ref and Elsevier DOI, a Crossref
/// record in Automation in Construction, an ICLR paper with only its arXiv DOI, and arXiv-only preprints. Null means the model is asked.
/// </summary>
public class PublicationCheckTests
{
    [Theory]
    [InlineData("http://arxiv.org/abs/2304.04780v1", "arXiv", "Computers & Security 2023", "10.1016/j.cose.2023.103201", true)]
    [InlineData("http://arxiv.org/abs/2304.04780v1", "arXiv", "Computers & Security 2023", null, true)]
    [InlineData("http://arxiv.org/abs/2304.04780v1", "arXiv", "arXiv Preprint Repository (arXiv:2304.04780v1)", "10.1016/j.cose.2023.103201", true)]
    [InlineData("http://arxiv.org/abs/2505.06701v1", "arXiv", "arXiv Preprint Repository (arXiv:2505.06701v1)", "10.48550/arXiv.2505.06701", false)]
    [InlineData("http://arxiv.org/abs/2505.06701v1", "arXiv", "Submitted to IEEE Transactions on Dependable and Secure Computing", "10.48550/arXiv.2505.06701", false)]
    [InlineData("CROSSREF_10.1016/j.autcon.2021.104097", "Crossref", "Automation in Construction", "10.1016/j.autcon.2021.104097", true)]
    [InlineData("OPENALEX_W1", "OpenAlex", "", "10.48550/arXiv.2104.13155", false)]
    [InlineData("OPENALEX_W2", "OpenAlex", "SSRN Electronic Journal", "10.2139/ssrn.4812345", false)]
    [InlineData("OPENALEX_W4", "OpenAlex", "medRxiv", null, false)]
    [InlineData("OPENALEX_W4402500863", "OpenAlex", "International Conference on Learning Representations", "10.48550/arxiv.2408.08435", true)]
    [InlineData("OPENALEX_W4328052330", "OpenAlex", "Machine Learning", "10.1007/s10994-023-06309-w", true)]
    [InlineData("OPENALEX_W3", "OpenAlex", "Field Crops Research", null, null)]
    [InlineData("SEMANTIC_1", "Semantic Scholar", "", "10.47989/ir31iConf64115", null)]
    [InlineData("IEEE_123", "IEEE Xplore", "", null, true)]
    [InlineData("SCOPUS_ID:85", "Scopus", "Computers & Security", null, true)]
    [InlineData("SCOPUS_ID:86", "Scopus", "SSRN Preprint", null, false)]
    public void TheMetadataDecidesWhenItSays(string id, string source, string venue, string? doi, bool? peerReviewed)
    {
        var paper = new AcademicPaper(id, "A record", "An abstract.", "Published: 2023", new() { "A. Author" }, venue, doi);

        Assert.Equal(peerReviewed, PublicationCheck.PeerReviewed(paper, source));
    }
}
