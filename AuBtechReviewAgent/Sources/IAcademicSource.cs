namespace AuBtechReviewAgent;

// The contracts of a bibliographic source and of a citation index.
// LastRawResponses holds the answers of the last search exactly as the source sent them; the run saves them in
// SourceResponses/ because search results change over time, and this is the only way to show later what a search returned
// on the day. SearchScope is a limit the source adds to every query on its own (arXiv's categories, issue #774); it is
// part of the search cache's key, so an answer under another limit is never reused. Years is the publication years the
// source sends to its database with every search (issue #1114); a source that sends none leaves it empty, and the search
// log then says the years were checked only after the search.
// ICitationGraph lists a paper's references and the papers citing it (OpenAlex). GetCitationPoolAsync gives a wider pool
// with citation counts for a seed study, so the caller can rank them in code; a graph without one gives its neighbours.
// GetAbstractAsync gives a record's abstract by its DOI, for a record the search returned without one (#1300); a graph
// without abstracts gives none.
// FindReviewsAsync finds earlier reviews on a topic (PriorReviewSearch); a graph without such a search gives null.
public interface IAcademicSource
{
    string SourceName { get; }
    Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5);

    IReadOnlyList<string> LastRawResponses => Array.Empty<string>();

    string SearchScope => "";

    SearchYears Years => default;
}

public record CitationNeighbours(List<AcademicPaper> Backward, List<AcademicPaper> Forward, IReadOnlyList<string> RawResponses);

public interface ICitationGraph
{
    string SourceName { get; }
    Task<CitationNeighbours> GetCitationNeighboursAsync(string doi, int perDirection);

    Task<PriorReviewHits?> FindReviewsAsync(string query, int limit, int toYear) => Task.FromResult<PriorReviewHits?>(null);

    Task<CitationNeighbours> GetCitationPoolAsync(string doi, int poolPerDirection) => GetCitationNeighboursAsync(doi, poolPerDirection);

    Task<int?> GetCitedByCountAsync(string doi) => Task.FromResult<int?>(null);

    Task<string?> GetAbstractAsync(string doi) => Task.FromResult<string?>(null);
}
