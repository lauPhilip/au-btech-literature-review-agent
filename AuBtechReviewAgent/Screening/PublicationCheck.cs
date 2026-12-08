using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Whether a record's metadata already says if it was published after peer review, for the "Peer-reviewed only" filter
// (#1298). In the benchmark runs on ceb7323 the filter removed 148 of El-Attar's records and 164 of Tasarsu's as
// un-reviewed preprints; 84 of El-Attar's had a publisher's DOI and a journal or proceedings name. An arXiv copy passed
// only when its text said "Journal of" or "Proceedings of", so the copy of Bridges et al. (2023), journal_ref
// "Computers & Security", DOI 10.1016/j.cose.2023.103201 and one of the review's own studies, was removed; other
// records went to a model that read only title, venue and abstract and removed Automation in Construction papers.
// The metadata now decides when it can: Scopus keeps its old rule and IEEE Xplore holds only published work. An arXiv
// record is published when arXiv gives a journal_ref that does not say it is only submitted, or a publisher's DOI, and
// otherwise it is a preprint. Any other record is a preprint when its venue is a preprint server, and published when
// it names a venue and has a DOI: OpenAlex, Semantic Scholar and Crossref leave the venue empty for a repository copy,
// and an ICLR or ICML paper often has only its arXiv DOI beside the conference's name. A record whose only DOI is a
// preprint server's and that names no venue is a preprint. Null means the metadata does not say, and the model
// is asked, as for a record with a venue and no DOI or a DOI and no venue. On the ceb7323 runs this kept 151 of the 312 records the filter
// had removed and removed none it had kept.
public static partial class PublicationCheck
{
    private const string ArxivPlaceholderVenue = "arXiv Preprint Repository";

    public static bool? PeerReviewed(AcademicPaper paper, string sourceName)
    {
        if (paper.Id.StartsWith("SCOPUS_ID:") || sourceName.Contains("ScienceDirect", StringComparison.OrdinalIgnoreCase))
            return !string.IsNullOrEmpty(paper.JournalSource) && !paper.JournalSource.Contains("Preprint", StringComparison.OrdinalIgnoreCase);
        if (paper.Id.StartsWith("IEEE_") || sourceName.Contains("IEEE", StringComparison.OrdinalIgnoreCase))
            return true;
        bool hasVenue = HasVenue(paper.JournalSource);
        bool preprintVenue = hasVenue && NotYetPublished().IsMatch(paper.JournalSource);
        bool hasDoi = !string.IsNullOrWhiteSpace(paper.Doi);
        bool publisherDoi = hasDoi && !PreprintDoiPrefixes.Any(p => paper.Doi!.Trim().StartsWith(p, StringComparison.OrdinalIgnoreCase));
        if (IsArxiv(paper, sourceName)) return (hasVenue && !preprintVenue) || publisherDoi;
        if (preprintVenue) return false;
        if (hasVenue && hasDoi) return true;
        if (hasDoi && !publisherDoi) return false;
        return null;
    }

    private static bool IsArxiv(AcademicPaper paper, string sourceName) =>
        paper.Id.Contains("arxiv.org", StringComparison.OrdinalIgnoreCase) || sourceName.Contains("arXiv", StringComparison.OrdinalIgnoreCase);

    private static bool HasVenue(string? venue) =>
        !string.IsNullOrWhiteSpace(venue) && !venue.StartsWith(ArxivPlaceholderVenue, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\b(submitted|under review|in review|preprints?|working papers?|ssrn|research square|zenodo|figshare)\b|rxiv", RegexOptions.IgnoreCase)]
    private static partial Regex NotYetPublished();

    private static readonly string[] PreprintDoiPrefixes =
    {
        "10.48550/", "10.2139/", "10.1101/", "10.31219/", "10.31234/", "10.31235/", "10.31222/", "10.31224/", "10.20944/",
        "10.21203/", "10.36227/", "10.22541/", "10.26434/", "10.5281/", "10.6084/", "10.32942/", "10.35542/",
    };
}
