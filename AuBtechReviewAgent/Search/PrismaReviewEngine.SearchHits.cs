using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The match count before a run (issue #1385, SearchHits): the request's search strings sent to the databases a start
// would search, with the same keys, publication years and arXiv categories, so a count reads as the run's first page
// would. A database without a usable key is left out, as a start leaves it out; the server's Elsevier and IEEE keys are
// used only for a developer-token caller (ResolveKeys). No model is asked and nothing is written.
public partial class PrismaReviewEngine
{
    public Task<SearchHitCheck> CountSearchHitsAsync(ReviewRequest request, CancellationToken stop = default)
    {
        var availability = GetSourceAvailability(request.UserKeys);
        var (_, elsevier, ieee, scholar) = ResolveKeys(request.UserKeys);
        int yearFrom = request.YearFrom, yearTo = request.YearTo;
        if (yearFrom > 0 && yearTo > 0 && yearFrom > yearTo) (yearFrom, yearTo) = (yearTo, yearFrom);
        var keys = SelectedSourceKeys(request).Where(k => availability.TryGetValue(k, out bool usable) && usable).ToList();
        var sources = keys.Select(k => (k, CreateSource(k, elsevier, ieee, scholar, k == "arxiv" ? request.ArxivCategories?.ToList() : null, new SearchYears(yearFrom, yearTo))))
            .ToList();
        var strings = WithPrimaryQuery(request.Query, request.SearchStrings ?? Enumerable.Empty<string>());
        return SearchHits.CountAsync(sources, strings, stop);
    }
}
