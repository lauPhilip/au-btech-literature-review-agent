using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// Fills a missing abstract before screening from another source's copy of the same record. The Scopus standard view has no
// abstract, so a Scopus record comes with an empty one (issue #1170); when OpenAlex, Crossref, Semantic Scholar or another
// source returned the same DOI in the same run, its abstract is used, and the record, its DOI and the source the abstract
// came from go to the ledger (AbstractFills in transparent-process.json), so a reader can see which abstract a decision
// rests on (rule 3). Every record the search returned is remembered, also the ones removed as duplicates or over the cap,
// as the copy that has the abstract is often the one the duplicate check removed. A placeholder is no abstract (see
// PlaceholderAbstract), so a record from an older search cache that carries one is emptied first. Nothing is guessed: a
// record is matched by its DOI alone, and one with no copy that has an abstract stays empty and is screened as such.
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

public record AbstractFillRecord(string PaperId, string Title, string? Doi, string AbstractFrom);
