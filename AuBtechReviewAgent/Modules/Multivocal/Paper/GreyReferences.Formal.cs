using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// A formal source's reference (block I-6), cited as the systematic review cites a study: its APA line from
// ApaCitationBuilder, and its BibTeX and RIS records from BibliographyExporter, numbered as in the source repository
// and in one key space with the grey entries. Each formal source is taken as the reference enrichment completed it
// (reference-enrichment.json, its authors and venue, and a title it mended, #1159), else as the database gave it. A source that rests on its abstract
// alone says so in each of them (decision 8). A screened formal source in screened.ris is the systematic review's
// record of it, then the same decision tags as a grey source.
public static partial class GreyReferences
{
    public const string AbstractOnlyNote = "abstract only: no open full text was found, so the review read the abstract";

    private static Dictionary<string, (AcademicPaper Paper, ReferenceDetails? Details)> Papers(MultivocalLedger ledger) =>
        ledger.FormalPool.GroupBy(s => MultivocalSearcher.AddressKey(s.Record.Url))
            .ToDictionary(g => g.Key, g => Completed(g.First().Paper!, ledger.References));

    public static (AcademicPaper Paper, ReferenceDetails? Details) Completed(AcademicPaper paper, ReferenceEnrichmentFile? references)
    {
        var completed = references?.References.FirstOrDefault(r => r.PaperId == paper.Id)?.Completed;
        return completed == null
            ? (paper, null)
            : (paper with { Title = completed.Title ?? paper.Title, Authors = completed.Authors.ToList(), JournalSource = completed.Venue }, completed.Details);
    }

    public static bool AbstractOnly(GreyReference r) => r.Paper != null && r.TextBasis == MultivocalPages.AbstractBasis;

    private static string FormalLine(GreyReference r) =>
        ApaCitationBuilder.Build(r.Paper!, r.Details).Citation + (AbstractOnly(r) ? $" ({AbstractOnlyNote})" : "");

    private static IncludedPaperMetricRow Row(AcademicPaper paper, ReferenceDetails? details, int number, string url)
    {
        var apa = ApaCitationBuilder.Build(paper, details);
        return new IncludedPaperMetricRow
        {
            Title = paper.Title ?? "",
            ApaCitation = apa.Citation,
            Year = apa.Year,
            VenueType = apa.VenueType,
            VenueName = apa.VenueName,
            Category = PrismaReviewEngine.SourceOfPaper(paper.Id).Category,
            ReferenceNumber = number,
            PaperId = paper.Id,
            Authors = paper.Authors ?? new List<string>(),
            Doi = Doi.Normalize(paper.Doi),
            Url = url,
            Details = apa.Details,
        };
    }

    private static string FormalBibTeX(GreyReference r, HashSet<string> used)
    {
        string entry = BibliographyExporter.ToBibTeX(new[] { Row(r.Paper!, r.Details, r.Number, r.Url) });
        var key = Regex.Match(entry, @"^@\w+\{([^,]+),");
        if (key.Success) entry = entry.Remove(key.Groups[1].Index, key.Groups[1].Length).Insert(key.Groups[1].Index, UniqueKey(key.Groups[1].Value, used));
        return AbstractOnly(r) ? entry.Replace($"reference [{r.Number}]}}", $"reference [{r.Number}]; {AbstractOnlyNote}}}") : entry;
    }

    private static string FormalRis(GreyReference r)
    {
        string record = BibliographyExporter.ToRis(new[] { Row(r.Paper!, r.Details, r.Number, r.Url) });
        string marks = (AbstractOnly(r) ? $"N1  - {Capital(AbstractOnlyNote)}{Environment.NewLine}" : "") + $"KW  - formal literature{Environment.NewLine}";
        int at = record.IndexOf("KW  - TraceableAI", StringComparison.Ordinal);
        return at < 0 ? record : record.Insert(at, marks);
    }

    private static string FormalScreenedRis(GreyScreening s, (AcademicPaper Paper, ReferenceDetails? Details) formal, IReadOnlyDictionary<string, int>? numbers)
    {
        string record = BibliographyExporter.ToRis(new[] { Row(formal.Paper, formal.Details, 0, WebAddress.IsHttp(s.Url) ? s.Url : "") });
        int end = record.IndexOf("N1  - Reference [", StringComparison.Ordinal);
        var sb = new StringBuilder(end < 0 ? record : record[..end]);
        sb.AppendLine("KW  - TraceableAI");
        sb.AppendLine("KW  - formal literature");
        AppendDecision(sb, s, numbers);
        return sb.ToString();
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
