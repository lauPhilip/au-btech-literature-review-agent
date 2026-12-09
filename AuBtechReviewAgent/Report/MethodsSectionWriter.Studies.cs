using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AuBtechReviewAgent;

// The methods items about the included studies, written from what the run actually produced, never by the model
// (AGENTS.md rule 2): data collection, data items and study risk of bias (PRISMA 2020 items 9-11) from the extraction
// and MMAT appraisal; the limitations of the review processes (item 23c: who screened, whether a person checked the
// decisions, how many included studies were read from their abstracts only, the search limits and the sources that
// could not be searched); and registration and protocol (item 24), whose list names the research questions when the run
// has them (#121). The protocol hash fingerprints the query, criteria, search strings, sources, cap and filter,
// replacing a hard-coded hash once printed on every report.
//
// The included set is described from the run's records only (years, sources, venue types), for the Review Output page
// and main.tex. It says "most of them in" a year only when more than half of the dated papers share it, and names venue
// types as noun phrases the abstract can take over ("1 article in a transactions journal"); run b0ead76c got both wrong
// (#965). Section 3 points to the appendix tables (#139) so the results still lead to the study characteristics and
// risk of bias (items 17 and 18): Table A.2 only when data was extracted, Table A.3 only when a study has an MMAT row.
// Non-empirical studies have no MMAT row and are named in a note instead, and a study with only a title is said not to
// have been appraised rather than called non-empirical (#148); a failed extraction stays in the table, because a reader
// should see it. Lists of references end "[12] and [13]", never "and [12], [13]" (#131). Markdown emphasis the model
// writes is stripped, keeping the words, so no literal asterisks reach the page or break the LaTeX. A rapid run's
// limitations also name its search shortcuts and their biases (RapidLimitsText, #1430).
// The included set counts records found by citation chaining under citation chaining, not under OpenAlex, and IEEE
// and ACM Transactions as journals (#1163).
// The limitations of the review count a study with neither an abstract nor a full text apart from those read from their
// abstracts (#1183, ReadingBasisText). The appendix pointer ends with counts of the reviewer's own extraction fields
// (#1028), such as "Setting: 5 industrial, 3 laboratory and 1 not reported.", for a field with at most
// StudyExtractor.MaxAllowed different values, so a free-text field does not become a long list.
public static partial class MethodsSectionWriter
{
    public static string DataAndAppraisal(IReadOnlyList<StudyExtraction> extractions, string? modelName = null, string temperature = ZeroTemperature)
    {
        if (extractions.Count == 0)
            return "No studies were included, so no data were extracted and no quality appraisal was carried out.";
        string model = string.IsNullOrWhiteSpace(modelName) ? ScreeningModelName : modelName;
        int failed = extractions.Count(e => e.Error != null);
        int fullText = extractions.Count(e => e.EvidenceBasis == "full text");
        var appraised = extractions.Where(e => e.Error == null && e.Appraisal.Count > 0).ToList();
        int notEmpirical = extractions.Count(e => e.Error == null && e.AppraisalCategory == "not_empirical");
        int answers = appraised.Sum(e => e.Appraisal.Count);
        int cantTell = appraised.Sum(e => e.Appraisal.Count(a => a.Answer == "cant_tell"));
        var values = extractions.Where(e => e.Error == null)
            .SelectMany(e => new[] { e.Method, e.Sample, e.Limitations }.Concat(e.KeyFindings))
            .Where(v => !v.Value.Equals("not reported", StringComparison.OrdinalIgnoreCase)).ToList();

        var sb = new StringBuilder();
        sb.Append($"For each included study, a language model {ModelInBrackets(model, temperature)} extracted the study type, method, sample, up to three key findings and the stated limitations. ");
        sb.Append($"It read the full text where it could be retrieved ({fullText} of {extractions.Count} studies) and otherwise the abstract. ");
        if (extractions.Any(e => e.KeyFindings.Any(f => f.Question != null)))
            sb.Append($"The passages were chosen with the words of the research questions weighted above the generic ones, and each key finding names the research question it bears on (checked in code against the questions); up to {StudyExtractor.ExtraFindings} further findings were kept for a study only when they answered a question none of its first three answered. ");
        int reused = extractions.Count(e => e.FromCache == true);
        if (reused > 0)
            sb.Append($"For {reused} stud{(reused == 1 ? "y" : "ies")}, the extraction was reused from an earlier identical one (same text, research questions, model and prompt version), marked in extraction.json. ");
        sb.Append("Every extracted value had to come with a verbatim quote, which was checked against the paper's text in code");
        sb.Append(values.Count > 0 ? $"; {values.Count(v => v.QuoteVerified)} of {values.Count} quotes were found. " : ". ");
        sb.Append("Study quality was appraised with the Mixed Methods Appraisal Tool (MMAT, 2018): the model chose the study category and answered its five criteria with yes, no or can't tell, each backed by a quote. An answer whose quote could not be found in the text was changed to can't tell. ");
        sb.Append(appraised.Count == 0
            ? "None of the included studies was appraised"
            : $"Of the included studies, {appraised.Count} {(appraised.Count == 1 ? "was" : "were")} appraised ({cantTell} of {answers} answers were can't tell)");
        sb.Append(notEmpirical > 0 ? $", and {notEmpirical} {(notEmpirical == 1 ? "was" : "were")} classified as non-empirical (for example position papers), to which MMAT does not apply. " : ". ");
        int noText = extractions.Count(e => e.AppraisalCategory == StudyExtractor.NotAppraised);
        if (noText > 0)
            sb.Append($"For {noText} stud{(noText == 1 ? "y" : "ies")}, neither an abstract nor a full text was found, so nothing was extracted from {(noText == 1 ? "it and it was" : "them and they were")} not appraised. ");
        if (failed > 0) sb.Append($"Extraction failed for {failed} stud{(failed == 1 ? "y" : "ies")}. ");
        sb.Append("MMAT is not used to compute an overall score. The appraisal was done by a language model without a second human appraiser, so it should be checked before use (see extraction.json).");
        return sb.ToString();
    }

    public static string ReviewProcessLimitations(ReviewState state, string screeningModel, string writingModel, string? secondScreeningModel = null)
    {
        var s = state.Stats;
        var sb = new StringBuilder("This review has limits of its own. ");
        sb.Append($"The records were screened by {(state.TargetedScreening is { } targeted ? TargetedScreeningText.ScreenedBy(targeted, screeningModel) : ScreenedBy(screeningModel, secondScreeningModel, state.DualScreeningRequested && s.DualScreened > 0))}");
        sb.Append(state.HumanScreeningReviewRequested && s.HumanReviewed > 0
            ? $", and a human reviewer checked {s.HumanReviewed} of the decisions. "
            : ", and no human reviewer checked the decisions within the tool. ");
        if (s.Included > 0)
        {
            int noText = PrismaFlowCounts.NoTextOf(state);
            string included = state.LivingUpdate == null ? "included" : "newly included";
            int abstractOnly = Math.Clamp(s.Included - s.FullTextRetrieved - noText, 0, s.Included);
            sb.Append(abstractOnly == 0 && noText == 0
                ? (s.Included == 1 ? $"The {included} study was read in full text. " : $"All {s.Included} {included} studies were read in full text. ")
                : abstractOnly == 0 ? ""
                : abstractOnly == s.Included
                    ? (s.Included == 1 ? $"No open-access full text was found for the {included} study, so it was read from its abstract only. "
                                       : $"No open-access full text was found for any of the {s.Included} {included} studies, so all were read from their abstracts only. ")
                    : $"Of the {s.Included} {included} studies, {abstractOnly} {(abstractOnly == 1 ? "was" : "were")} read from {(abstractOnly == 1 ? "its abstract" : "their abstracts")} only, because no open-access full text was found. ");
            sb.Append(ReadingBasisText.NoTextSentence(noText));
        }
        if (state.MaxResultsPerSource > 0)
            sb.Append($"The search took at most {state.MaxResultsPerSource} record{(state.MaxResultsPerSource == 1 ? "" : "s")} per source");
        else
            sb.Append("The search covered the selected sources");
        if (state.YearFrom > 0 && state.YearTo > 0) sb.Append($", published from {state.YearFrom} to {state.YearTo}");
        sb.Append(". ");
        var unavailable = state.UnavailableSources.Select(SourceCatalog.DisplayNameFor).ToList();
        if (unavailable.Count > 0)
            sb.Append($"{string.Join(" and ", unavailable)} could not be searched. ");
        sb.Append(RapidLimitsText.Limitations(state));
        sb.Append($"The extraction, the synthesis and the text were written by the language model {writingModel}; every cited sentence was checked against its source, but the review should be read by a person before it is relied on.");
        return sb.ToString();
    }

    public static string IncludedSet(IReadOnlyList<IncludedPaperMetricRow> records)
    {
        if (records.Count == 0) return "No papers were included, so there is no data to describe.";
        var years = records.Where(r => r.Year > 0).Select(r => r.Year).ToList();
        int noYear = records.Count - years.Count;
        string span = years.Count == 0 ? "None of the included papers has a publication year in its metadata."
            : years.Min() == years.Max() ? $"All dated papers were published in {years.Min()}."
            : $"The {records.Count} included papers were published between {years.Min()} and {years.Max()}{MostIn(years)}.";
        if (noYear > 0) span += $" The source metadata gives no year for {noYear} {(noYear == 1 ? "paper" : "papers")}.";
        string sources = string.Join(", ", records
            .GroupBy(PrismaReviewEngine.SourceLabel)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key == PrismaReviewEngine.ChainingLabel ? $"{g.Count()} from citation chaining" : $"{g.Count()} from {g.Key}"));
        int journals = records.Count(r => r.VenueType is "Journals" or "Transactions");
        int conferences = records.Count(r => r.VenueType is "Conferences" or "Proceedings");
        int books = records.Count(r => r.VenueType == ApaCitationBuilder.BookChapters);
        int other = records.Count - journals - conferences - books;
        return $"{span} By the source that first returned them: {sources}. By venue type: {VenueTypes(journals, conferences, books, other)}.";
    }

    private static string MostIn(List<int> years)
    {
        var top = years.GroupBy(y => y).OrderByDescending(g => g.Count()).First();
        return top.Count() * 2 > years.Count ? $", most of them in {top.Key}" : "";
    }

    public static string VenueNoun(string? venueType, int n)
    {
        string Of(string one, string many) => $"{n} {(n == 1 ? one : many)}";
        return (venueType ?? "") switch
        {
            "Journals" => Of("journal article", "journal articles"),
            "Transactions" => Of("article in a transactions journal", "articles in transactions journals"),
            "Conferences" or "Proceedings" => Of("conference paper", "conference papers"),
            ApaCitationBuilder.BookChapters => Of("book chapter", "book chapters"),
            "Preprints" => Of("preprint", "preprints"),
            _ => Of("record of another or unknown venue type", "records of another or unknown venue type"),
        };
    }

    private static string VenueTypes(int journals, int conferences, int books, int other)
    {
        var groups = new List<string>();
        if (journals > 0) groups.Add($"{journals} journal");
        if (conferences > 0) groups.Add($"{conferences} conference");
        if (books > 0) groups.Add($"{books} book chapter");
        if (other > 0) groups.Add($"{other} preprint or unknown");
        return groups.Count <= 1 ? string.Concat(groups) : string.Join(", ", groups.Take(groups.Count - 1)) + " and " + groups[^1];
    }

    public static string AppendixPointer(int includedStudies, IReadOnlyCollection<StudyExtraction>? extractions)
    {
        if (includedStudies == 0) return "";
        string text = "Table A.1 in the appendix lists each included study.";
        if (extractions is not { Count: > 0 }) return text;
        return text + (extractions.Any(ShowInAppraisalTable)
            ? " Table A.2 gives the data extracted from each study, and Table A.3 the quality appraisal of each study with MMAT 2018."
            : " Table A.2 gives the data extracted from each study.") + FieldCounts(extractions);
    }

    public static string FieldCounts(IEnumerable<StudyExtraction> extractions)
    {
        var values = extractions.Where(e => e.Error == null).SelectMany(e => e.Fields ?? new()).ToList();
        var sentences = values.GroupBy(f => f.Name, StringComparer.Ordinal)
            .Select(g => (Field: g.Key, Counts: g.GroupBy(f => f.Value, StringComparer.OrdinalIgnoreCase)
                .Select(v => (Value: v.First().Value, N: v.Count()))
                .OrderBy(v => v.Value == StudyExtractor.NotReported).ThenByDescending(v => v.N).ThenBy(v => v.Value, StringComparer.Ordinal).ToList()))
            .Where(f => f.Counts.Count(c => c.Value != StudyExtractor.NotReported) <= StudyExtractor.MaxAllowed)
            .Select(f => $" {f.Field}: {Natural(f.Counts.Select(c => $"{c.N} {c.Value}").ToList())}.");
        return string.Concat(sentences);
    }

    private static string Natural(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Concat(items) : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];

    public static string StripMarkdownEmphasis(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? "";
        string t = System.Text.RegularExpressions.Regex.Replace(text, @"\*\*(.+?)\*\*", "$1", System.Text.RegularExpressions.RegexOptions.Singleline);
        t = System.Text.RegularExpressions.Regex.Replace(t, @"__(.+?)__", "$1");
        t = System.Text.RegularExpressions.Regex.Replace(t, @"(?<![\w*])\*(?=\S)([^*\n]+?)(?<=\S)\*(?![\w*])", "$1");
        return t;
    }

    public static string Protocol(string? protocolSha256, DateTime createdUtc, bool hasResearchQuestions = false)
    {
        if (string.IsNullOrWhiteSpace(protocolSha256))
            return "No protocol was recorded for this run, and the review was not registered.";
        string questions = hasResearchQuestions ? "research questions, " : "";
        return $"The review was not registered. Its protocol (search query, objective, {questions}eligibility criteria, sources, limits and screening set-up) was written to protocol.md on {createdUtc:yyyy-MM-dd} (UTC) before any search was run, with SHA-256 fingerprint {protocolSha256[..16]}...; the extra search strings are appended to it as a dated amendment. The file is part of the run archive.";
    }

    public static string ComputeProtocolHash(
        string query, string objective, string inclusion, string exclusion,
        IEnumerable<string> perspectives, IEnumerable<string> selectedSourceKeys,
        int maxResultsPerSource, bool peerReviewOnly)
    {
        string canonical = string.Join("\n", new[]
        {
            query.Trim(), objective.Trim(), inclusion.Trim(), exclusion.Trim(),
            string.Join("|", perspectives.Select(p => p.Trim())),
            string.Join("|", selectedSourceKeys.OrderBy(k => k, StringComparer.Ordinal)),
            maxResultsPerSource.ToString(), peerReviewOnly ? "peer-reviewed-only" : "all",
        });
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash, 0, 4).ToLowerInvariant();
    }

    private static string JoinNatural(IReadOnlyList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        2 => $"{items[0]} and {items[1]}",
        _ => string.Join(", ", items.Take(items.Count - 1)) + ", and " + items[^1],
    };

    public static bool ShowInAppraisalTable(StudyExtraction e) =>
        e.Error != null || (e.AppraisalCategory != "not_empirical" && e.AppraisalCategory != StudyExtractor.NotAppraised);

    public static string NotAppraisedNote(IEnumerable<StudyExtraction> extractions, string rangeDash = "\u2013")
    {
        var left = extractions.Where(e => !ShowInAppraisalTable(e)).ToList();
        var nonEmpirical = left.Where(e => e.AppraisalCategory == "not_empirical").Select(e => e.ReferenceNumber).Distinct().OrderBy(n => n).ToList();
        var noText = left.Where(e => e.AppraisalCategory == StudyExtractor.NotAppraised).Select(e => e.ReferenceNumber).Distinct().OrderBy(n => n).ToList();
        var sentences = new List<string>();
        if (nonEmpirical.Count > 0)
            sentences.Add($"{Studies(nonEmpirical, rangeDash)} {(nonEmpirical.Count == 1 ? "was" : "were")} classified as non-empirical (for example reviews or position papers), to which MMAT does not apply.");
        if (noText.Count > 0)
            sentences.Add(sentences.Count == 0
                ? $"{Studies(noText, rangeDash)} {(noText.Count == 1 ? "was" : "were")} not appraised, because neither an abstract nor a full text was available."
                : $"Neither an abstract nor a full text was available for {Studies(noText, rangeDash)}, so {(noText.Count == 1 ? "it was" : "they were")} not appraised.");
        return sentences.Count == 0 ? "" : "Not shown: " + string.Join(" ", sentences);
    }

    private static string Studies(List<int> refs, string rangeDash)
    {
        var parts = new List<string>();
        for (int i = 0; i < refs.Count; i++)
        {
            int start = refs[i];
            while (i + 1 < refs.Count && refs[i + 1] == refs[i] + 1) i++;
            int end = refs[i];
            if (end == start + 1) parts.AddRange(new[] { $"[{start}]", $"[{end}]" });
            else parts.Add(end == start ? $"[{start}]" : $"[{start}]{rangeDash}[{end}]");
        }
        string list = parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[^1];
        return $"{refs.Count} {(refs.Count == 1 ? "study" : "studies")} ({list})";
    }
}
