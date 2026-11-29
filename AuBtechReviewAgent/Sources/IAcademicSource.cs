namespace AuBtechReviewAgent;

public interface IAcademicSource
{
    string SourceName { get; }
    Task<List<AcademicPaper>> FetchPapersAsync(string query, int maxResults = 5);

    /// <summary>
    /// The raw response bodies received by the most recent <see cref="FetchPapersAsync"/> call, exactly as the
    /// source sent them. They are saved with the run (SourceResponses/) because search results change over
    /// time: this is the only way to show later what a search actually returned on the day.
    /// </summary>
    IReadOnlyList<string> LastRawResponses => Array.Empty<string>();

    /// <summary>
    /// A limit the source adds to every query on its own (arXiv's subject categories, issue #774), or empty. It is part
    /// of the search cache's key, so an answer to the same string under another limit is never reused.
    /// </summary>
    string SearchScope => "";
}

/// <summary>Papers linked to one paper by citations, plus the raw responses they came from.</summary>
public record CitationNeighbours(List<AcademicPaper> Backward, List<AcademicPaper> Forward, IReadOnlyList<string> RawResponses);

/// <summary>A citation index that can list the references of a paper and the papers citing it (OpenAlex).</summary>
public interface ICitationGraph
{
    string SourceName { get; }
    Task<CitationNeighbours> GetCitationNeighboursAsync(string doi, int perDirection);

    /// <summary>
    /// A wider pool of neighbours for one seed study, with citation counts, so the caller can rank them in code: up to
    /// <paramref name="poolPerDirection"/> works it cites and that cite it. A graph without a wider look-up gives its
    /// ordinary neighbours.
    /// </summary>
    Task<CitationNeighbours> GetCitationPoolAsync(string doi, int poolPerDirection) => GetCitationNeighboursAsync(doi, poolPerDirection);
}
