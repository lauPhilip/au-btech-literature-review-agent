using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The seed step of citation chaining, shared by the systematic review and the multivocal review's formal pool, and the
// record of it kept on file (SeedChainingRecord).
// Rules: seeds are chosen in code, never by a model. The included records with a DOI, a citation count and a year are
// ranked by citations per year since publication (the count divided by the years since publication, the publication year
// counting as one), so a recent study can compete with an old one; ties go to more citations, then the newer study, then
// the record id, so every run of the same ledger picks the same seeds. Each seed is built out one round in both directions,
// one seed after another so OpenAlex is asked politely; its neighbours are ranked the same way, and works without a count
// or a year come after those that can be ranked, in the graph's order. A failed look-up is noted on its seed and the
// others go on. Backward, Forward and Identified count records before the duplicate and year checks; WithoutCount is the
// included records with a DOI that could not be ranked. An included record whose database gave no citation count (IEEE
// Xplore gives none, #1195) has it looked up in the citation index by DOI first, one after another, and every look-up,
// with the count found or the error, is on file (CountLookups).
public sealed class CitationSeed
{
    public int Rank { get; set; }
    public string PaperId { get; set; } = "";
    public string Title { get; set; } = "";
    public int Year { get; set; }
    public int CitedByCount { get; set; }
    public double CitationsPerYear { get; set; }
    public string Doi { get; set; } = "";
    public int Backward { get; set; }
    public int Forward { get; set; }
    public string? Error { get; set; }
}

public sealed record SeedCandidate(string PaperId, string Title, int Year, int? CitedByCount, string? Doi);

public sealed record CitedByLookup(string PaperId, string Doi, int? Count, string? Error);

public sealed class SeedChainingRecord
{
    public int ReferenceYear { get; set; }
    public int SeedsWanted { get; set; }
    public int PerDirection { get; set; }
    public int PoolPerDirection { get; set; }
    public int Candidates { get; set; }
    public int WithoutCount { get; set; }
    public int Identified { get; set; }
    public List<CitationSeed> Seeds { get; set; } = new();
    public List<CitedByLookup> CountLookups { get; set; } = new();
}

public sealed record SeedNeighbours(CitationSeed Seed, List<AcademicPaper> Backward, List<AcademicPaper> Forward, IReadOnlyList<string> RawResponses);

public static class CitationSeeds
{
    public const int PoolPerDirection = OpenAlexSource.MaxPoolPerDirection;

    public static double PerYear(int citedBy, int year, int referenceYear) => citedBy / (double)Math.Max(1, referenceYear - year + 1);

    public static SeedChainingRecord Select(IEnumerable<SeedCandidate> included, int count, int perDirection, int referenceYear)
    {
        var withDoi = included.Where(c => Doi.Normalize(c.Doi) != null).ToList();
        var rankable = withDoi.Where(c => c.CitedByCount != null && c.Year > 0).ToList();
        var record = new SeedChainingRecord
        {
            ReferenceYear = referenceYear,
            SeedsWanted = count,
            PerDirection = perDirection,
            PoolPerDirection = PoolPerDirection,
            Candidates = rankable.Count,
            WithoutCount = withDoi.Count - rankable.Count,
        };
        record.Seeds = rankable
            .OrderByDescending(c => PerYear(c.CitedByCount!.Value, c.Year, referenceYear))
            .ThenByDescending(c => c.CitedByCount!.Value)
            .ThenByDescending(c => c.Year)
            .ThenBy(c => c.PaperId, StringComparer.Ordinal)
            .Take(Math.Max(0, count))
            .Select((c, i) => new CitationSeed
            {
                Rank = i + 1,
                PaperId = c.PaperId,
                Title = c.Title,
                Year = c.Year,
                CitedByCount = c.CitedByCount!.Value,
                CitationsPerYear = Math.Round(PerYear(c.CitedByCount!.Value, c.Year, referenceYear), 2),
                Doi = Doi.Normalize(c.Doi)!,
            })
            .ToList();
        return record;
    }

    public static async Task<(List<SeedCandidate> Candidates, List<CitedByLookup> Lookups)> LookUpCountsAsync(ICitationGraph graph,
        IEnumerable<SeedCandidate> included, Func<string, string> sanitize)
    {
        var list = included.ToList();
        var lookups = new List<CitedByLookup>();
        for (int i = 0; i < list.Count; i++)
        {
            string? doi = Doi.Normalize(list[i].Doi);
            if (doi == null || list[i].CitedByCount != null) continue;
            try
            {
                int? count = await graph.GetCitedByCountAsync(doi);
                lookups.Add(new CitedByLookup(list[i].PaperId, doi, count, null));
                if (count != null) list[i] = list[i] with { CitedByCount = count };
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                lookups.Add(new CitedByLookup(list[i].PaperId, doi, null, sanitize(ex.Message)));
            }
        }
        return (list, lookups);
    }

    public static List<AcademicPaper> TopNeighbours(IEnumerable<AcademicPaper> pool, int take, int referenceYear)
    {
        var list = pool.Select((p, i) => (Paper: p, Index: i, Year: ApaCitationBuilder.ExtractYear(p.PublishedDate))).ToList();
        var ranked = list.Where(x => x.Paper.CitedByCount != null && x.Year > 0)
            .OrderByDescending(x => PerYear(x.Paper.CitedByCount!.Value, x.Year, referenceYear))
            .ThenByDescending(x => x.Paper.CitedByCount!.Value)
            .ThenByDescending(x => x.Year)
            .ThenBy(x => x.Paper.Id, StringComparer.Ordinal);
        var unranked = list.Where(x => x.Paper.CitedByCount == null || x.Year <= 0).OrderBy(x => x.Index);
        return ranked.Concat(unranked).Take(Math.Max(0, take)).Select(x => x.Paper).ToList();
    }

    public static async Task<List<SeedNeighbours>> BuildOutAsync(ICitationGraph graph, SeedChainingRecord record, Func<string, string> sanitize, Action<int>? seedDone = null)
    {
        var results = new List<SeedNeighbours>();
        foreach (var seed in record.Seeds)
        {
            try
            {
                var pool = await graph.GetCitationPoolAsync(seed.Doi, record.PoolPerDirection);
                var backward = TopNeighbours(pool.Backward, record.PerDirection, record.ReferenceYear);
                var forward = TopNeighbours(pool.Forward, record.PerDirection, record.ReferenceYear);
                seed.Backward = backward.Count;
                seed.Forward = forward.Count;
                results.Add(new SeedNeighbours(seed, backward, forward, pool.RawResponses));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                seed.Error = sanitize(ex.Message);
                results.Add(new SeedNeighbours(seed, new(), new(), Array.Empty<string>()));
            }
            seedDone?.Invoke(results.Count);
        }
        record.Identified = record.Seeds.Sum(s => s.Backward + s.Forward);
        return results;
    }
}
