using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Fills a missing abstract before screening from another source's copy of the same record. The Scopus standard view has no
// abstract, so a Scopus record comes with an empty one (issue #1170); when OpenAlex, Crossref, Semantic Scholar or another
// source returned the same DOI in the same run, its abstract is used, and the record, its DOI and the source the abstract
// came from go to the ledger (AbstractFills in transparent-process.json), so a reader can see which abstract a decision
// rests on (rule 3). Every record the search returned is remembered, also the ones removed as duplicates or over the cap,
// as the copy that has the abstract is often the one the duplicate check removed. A placeholder is no abstract (see
// PlaceholderAbstract), so a record from an older search cache that carries one is emptied first. Nothing is guessed: a
// record is matched by its DOI alone. A record with a DOI and no copy that has an abstract is then looked up by its DOI in
// the citation index (OpenAlex, #1300: every Scopus record of the 8 December benchmark runs was screened from its title
// alone), a few at a time, and the ledger names the index as the source; one the index has no abstract for, or that
// fails, stays empty and is screened as such.
public sealed class AbstractCopies
{
    private readonly Dictionary<string, (string Text, string Source)> _byDoi = new(StringComparer.OrdinalIgnoreCase);

    public void Remember(AcademicPaper paper, string sourceName)
    {
        string? doi = Doi.Normalize(paper.Doi);
        string text = PlaceholderAbstract.Clean(paper.Abstract).Trim();
        if (doi != null && text.Length > 0) _byDoi.TryAdd(doi, (text, sourceName));
    }

    public List<(AcademicPaper Paper, string SourceName)> Fill(List<(AcademicPaper Paper, string SourceName)> candidates, List<AbstractFillRecord> ledger)
    {
        var filled = new List<(AcademicPaper, string)>(candidates.Count);
        foreach (var (paper, sourceName) in candidates)
        {
            string own = PlaceholderAbstract.Clean(paper.Abstract);
            string? doi = Doi.Normalize(paper.Doi);
            if (own.Trim().Length == 0 && doi != null && _byDoi.TryGetValue(doi, out var copy) && !copy.Source.Equals(sourceName, StringComparison.Ordinal))
            {
                ledger.Add(new AbstractFillRecord(paper.Id, paper.Title, doi, copy.Source));
                filled.Add((paper with { Abstract = copy.Text }, sourceName));
            }
            else filled.Add((own == paper.Abstract ? paper : paper with { Abstract = own }, sourceName));
        }
        return filled;
    }
}

public static class AbstractLookup
{
    public const int Parallelism = 4;

    public static async Task<List<(AcademicPaper Paper, string SourceName)>> FillAsync(List<(AcademicPaper Paper, string SourceName)> candidates,
        ICitationGraph graph, List<AbstractFillRecord> ledger)
    {
        using var throttle = new SemaphoreSlim(Parallelism);
        var work = candidates.Select(async Task<((AcademicPaper Paper, string SourceName) c, string? text)> (c) =>
        {
            string? doi = Doi.Normalize(c.Paper.Doi);
            if (doi == null || PlaceholderAbstract.Clean(c.Paper.Abstract).Trim().Length > 0) return (c, null);
            await throttle.WaitAsync();
            try { return (c, await graph.GetAbstractAsync(doi)); }
            catch (Exception) { return (c, null); }
            finally { throttle.Release(); }
        }).ToList();
        var filled = new List<(AcademicPaper, string)>(candidates.Count);
        foreach (var task in work)
        {
            var (c, text) = await task;
            if (string.IsNullOrWhiteSpace(text)) { filled.Add(c); continue; }
            ledger.Add(new AbstractFillRecord(c.Paper.Id, c.Paper.Title, Doi.Normalize(c.Paper.Doi), $"{graph.SourceName} (looked up by DOI)"));
            filled.Add((c.Paper with { Abstract = text }, c.SourceName));
        }
        return filled;
    }
}

public record AbstractFillRecord(string PaperId, string Title, string? Doi, string AbstractFrom);
