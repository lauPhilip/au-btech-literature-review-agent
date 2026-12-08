using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The reference enrichment of a multivocal run's formal pool (MLR I-6), the same step the systematic review takes
// before it numbers its references (ReferenceEnricher). Each extracted academic source with a DOI or an arXiv number is
// looked up at Crossref, OpenAlex or arXiv, as the systematic review's record of an included study; its answers are
// saved in SourceResponses/ and reused, an answer whose title names another work is refused, and no model is called.
// Grey sources are not touched. The ledger keeps the record as the database gave it; the completed fields are written
// to reference-enrichment.json, which MultivocalSearcher.LoadLedger attaches to the ledger, and the formal references
// are cited from there. A run with no extracted formal source gets no file.
//
// The completed references are then checked against their registry records, as the systematic review's are
// (ReferenceRealityCheck, issue #1097): the title, the first author's family name and the year, by DOI, arXiv number or
// title, with the same saved answers, so a record the enrichment fetched is not asked for again. The verdicts go to
// reference-reality.json and never change a reference. Grey sources have no registry record and are not checked here.
public static class MultivocalReferenceEnrichment
{
    public static async Task<ReferenceEnrichmentFile?> RunAsync(string folder, MultivocalLedger ledger, MultivocalExtractionFile extraction,
        Func<string, Task<string>> get, string contactEmail = "", string openAlexKey = "")
    {
        var numbers = MultivocalReporter.SourceNumbers(extraction);
        var papers = ledger.FormalPool
            .Where(s => numbers.ContainsKey(MultivocalSearcher.AddressKey(s.Record.Url)))
            .Select(s => s.Paper!)
            .GroupBy(p => p.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();
        if (papers.Count == 0) return null;

        var (completed, audit) = await new ReferenceEnricher(get, contactEmail, openAlexKey).EnrichAsync(papers.Select(AsRecord).ToList(), folder);
        await SafeFile.WriteAllTextAsync(Path.Join(folder, ReferenceEnrichmentFile.FileName),
            JsonSerializer.Serialize(audit, new JsonSerializerOptions { WriteIndented = true }));
        ledger.References = audit;
        var reality = await ReferenceRealityCheck.CheckAsync(completed, folder, get,
            url => OpenSourceHttp.WithMailto(url, contactEmail), url => OpenAlexUrl(url, contactEmail, openAlexKey));
        await SafeFile.WriteAllTextAsync(Path.Join(folder, ReferenceRealityFile.FileName),
            JsonSerializer.Serialize(reality, new JsonSerializerOptions { WriteIndented = true }));
        return audit;
    }

    private static string OpenAlexUrl(string url, string contactEmail, string openAlexKey)
    {
        string withMail = OpenSourceHttp.WithMailto(url, contactEmail);
        return string.IsNullOrWhiteSpace(openAlexKey) ? withMail
            : withMail + (withMail.Contains('?') ? "&" : "?") + "api_key=" + Uri.EscapeDataString(openAlexKey.Trim());
    }

    private static ScreeningLog AsRecord(AcademicPaper paper)
    {
        var apa = ApaCitationBuilder.Build(paper);
        return new ScreeningLog(paper.Id, paper.Title ?? "", "Included", "", apa.Citation, "", apa.VenueType, apa.VenueName, apa.Year,
            paper.Authors ?? new List<string>(), Doi.Normalize(paper.Doi), paper.Url, Details: apa.Details);
    }
}
