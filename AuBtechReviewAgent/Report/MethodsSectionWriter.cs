using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AuBtechReviewAgent;

// Writes the PRISMA methods items (5 Eligibility, 6 Information sources, 7 Search strategy, 8 Selection process) from
// what the run actually did, instead of asking the language model to describe it. The model used to get these wrong in
// ways a reader cannot spot: it listed databases that were never queried, called preprints "peer-reviewed" with the
// filter switched off, and described "a researcher manually reviewed borderline cases" in a pipeline with no human
// step. These are facts about the run, so they are rendered from the run's own configuration and ledger.
//
// The arXiv category limit is stated when the run had one, as ArxivSource.QueryUrl writes it to the query (#774). The
// cap counts records that go on to screening, after duplicates and the year filter, so a source can show more records
// identified in the flow diagram than the cap (#150). The extra search strings are reported as actually run, against
// how many sources and with what each added (#562), since a source stops taking strings once its cap is filled; older
// runs without yields state only the rule; the sentence names them as the additional strings rather than opening on a
// quotation mark (#1204), and when every additional string ran everywhere it does not quote them again after the list;
// a source whose search for a string failed is named as a failure, not counted as run (#1164). The seed step of citation
// chaining, shared by every kind of review, is written from the seed record on file, naming the citation counts looked
// up in OpenAlex (#1195). A model's name is bracketed once, with further details after commas (#120), and
// a low kappa despite high agreement gets a sentence explaining that most agreement is expected by chance when nearly
// every record gets the same decision (#122). A rapid run's targeted second screening is described by TargetedScreeningText
// instead of the sentence that every record was screened twice (decision 0021).
public static partial class MethodsSectionWriter
{
    public const string ScreeningModelName = "Mistral Large (mistral-large-latest)";

    public static string Eligibility(string inclusion, string exclusion, bool peerReviewOnly)
    {
        var sb = new StringBuilder();
        sb.Append($"Records were eligible if they met the inclusion criterion: \"{inclusion.Trim().TrimEnd('.')}\". ");
        sb.Append($"Records were excluded if they met the exclusion criterion: \"{exclusion.Trim().TrimEnd('.')}\". ");
        sb.Append(peerReviewOnly
            ? "The peer-reviewed-only filter was enabled, so records classified as preprints or working papers were removed before screening."
            : "The peer-reviewed-only filter was disabled, so preprints and other non-peer-reviewed records were eligible.");
        return sb.ToString();
    }

    public static string InformationSources(
        IReadOnlyList<string> selectedSourceNames,
        IReadOnlyList<string> unavailableSourceNames,
        IReadOnlyList<PlatformSearchLog> searchLogs,
        DateTime runDateUtc,
        int identifiedViaCitations = 0,
        bool citationChaining = false,
        SeedChainingRecord? seeds = null,
        IReadOnlyList<string>? arxivCategories = null)
    {
        var sb = new StringBuilder();
        var queried = searchLogs.Select(l => l.SourceName).Distinct().ToList();

        if (queried.Count == 0)
        {
            sb.Append("No bibliographic source was queried in this run. ");
        }
        else
        {
            sb.Append($"The following sources were searched on {runDateUtc:yyyy-MM-dd} (UTC): {JoinNatural(selectedSourceNames.Except(unavailableSourceNames).ToList())}. ");
            if (arxivCategories is { Count: > 0 })
                sb.Append($"The arXiv search was limited to the subject {(arxivCategories.Count == 1 ? "category" : "categories")} {ArxivCategories.Natural(arxivCategories)}; the other sources were not limited by subject. ");
        }

        if (unavailableSourceNames.Count > 0)
        {
            sb.Append($"{JoinNatural(unavailableSourceNames.ToList())} {(unavailableSourceNames.Count == 1 ? "was" : "were")} selected but could not be searched because no API key was configured. ");
        }

        var faulted = searchLogs
            .Where(l => !l.Status.StartsWith("Completed", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.SourceName).Distinct().ToList();
        if (faulted.Count > 0)
        {
            sb.Append($"At least one query to {JoinNatural(faulted)} failed; the failed requests are listed in the run ledger (transparent-process.json). ");
        }

        if (citationChaining && seeds != null)
        {
            sb.Append("In addition, one round of citation chaining was run through OpenAlex, in both directions: the works a study cites and the works citing it. ");
            sb.Append(SeedChaining(seeds));
            int other = Math.Max(0, identifiedViaCitations - seeds.Identified);
            sb.Append($"For every {(seeds.Seeds.Count > 0 ? "other " : "")}included record with a DOI, up to a fixed number of the works it cites and of the works citing it were retrieved ({other} record{(other == 1 ? "" : "s")} identified this way). ");
            sb.Append("All records found by citation chaining were screened in the same way. ");
            sb.Append("No other databases, registers or websites were consulted.");
        }
        else if (citationChaining)
        {
            sb.Append($"In addition, one round of citation chaining was run through OpenAlex: for every included record with a DOI, up to a fixed number of the works it cites and of the works citing it were retrieved ({identifiedViaCitations} record{(identifiedViaCitations == 1 ? "" : "s")} identified this way) and screened in the same way. ");
            sb.Append("No other databases, registers or websites were consulted.");
        }
        else
        {
            sb.Append("No other databases, registers, websites or reference lists were consulted.");
        }
        return sb.ToString().Trim();
    }

    public static string SeedChaining(SeedChainingRecord? seeds, string records = "included record", string listed = "The appendix lists the seeds. ",
        bool failedChainedOrdinarily = true)
    {
        if (seeds == null) return "";
        string Plural(int n, string one) => n == 1 ? one : one.EndsWith('y') ? one[..^1] + "ies" : one + "s";
        var looked = seeds.CountLookups ?? new List<CitedByLookup>();
        int foundCounts = looked.Count(l => l.Count != null);
        if (seeds.Seeds.Count == 0)
            return seeds.WithoutCount > 0
                ? $"No seed studies were chosen, because none of the {seeds.WithoutCount} {Plural(seeds.WithoutCount, records)} with a DOI had a citation count and a year in its database's metadata{(looked.Count > 0 ? " or in OpenAlex" : "")}. "
                : $"No seed studies were chosen, because no {records} had a DOI. ";
        var sb = new StringBuilder();
        int n = seeds.Seeds.Count;
        sb.Append($"First, the {(n == 1 ? "" : n + " ")}{Plural(n, records)} with the most citations per year {(n == 1 ? "was taken as the seed study" : "were taken as seed studies")}. ");
        if (looked.Count > 0)
            sb.Append($"For the {looked.Count} {Plural(looked.Count, records)} with a DOI whose database gave no citation count, the count was looked up in OpenAlex by DOI, and {foundCounts} {(foundCounts == 1 ? "was" : "were")} found. ");
        sb.Append($"Citations per year are the citation count in the database's metadata{(foundCounts > 0 ? " or OpenAlex" : "")} on the day of the search divided by the years from publication to {seeds.ReferenceYear}, the publication year counting as one, so a recent study could compete with an older one; ties went to more citations, then to the newer study. ");
        sb.Append("The seeds were chosen in code from these counts, not by a language model, and only from records already included at screening, so a highly cited but irrelevant paper could not become a seed. ");
        if (seeds.WithoutCount > 0)
            sb.Append($"Of the {records}s with a DOI, {seeds.WithoutCount} had no citation count or year and could not be ranked. ");
        string kept = seeds.PerDirection == 1 ? "the one with the most citations per year in each direction was" : $"the {seeds.PerDirection} with the most citations per year in each direction were";
        sb.Append($"For each seed, up to {seeds.PoolPerDirection} of the works it cites and up to {seeds.PoolPerDirection} of the most cited works citing it were retrieved from OpenAlex and ranked the same way, and {kept} kept ({seeds.Identified} record{(seeds.Identified == 1 ? "" : "s")} identified this way). ");
        int failed = seeds.Seeds.Count(x => x.Error != null);
        if (failed > 0)
            sb.Append($"The look-up failed for {failed} seed{(failed == 1 ? "" : "s")}, " + (failedChainedOrdinarily
                ? $"which {(failed == 1 ? "was" : "were")} chained like the other included records instead. "
                : $"so nothing was found from {(failed == 1 ? "it" : "them")}. "));
        sb.Append(listed);
        return sb.ToString();
    }

    public static string SearchStrategy(
        string primaryQuery,
        IReadOnlyList<string> perspectives,
        int maxResultsPerSource,
        int duplicatesRemoved,
        int cappedBeyondMax,
        int yearFrom = 0,
        int yearTo = 0,
        int outsideDateRange = 0,
        bool reviewedByReviewer = false,
        IReadOnlyList<SearchStringYield>? yields = null)
    {
        var sb = new StringBuilder();
        sb.Append($"The primary search string was \"{primaryQuery.Trim()}\". ");

        var extra = perspectives.Skip(1).ToList();
        if (extra.Count > 0)
        {
            sb.Append(reviewedByReviewer
                ? $"To improve recall, {extra.Count} additional search string{(extra.Count == 1 ? " was" : "s were")} proposed by the language model and checked and approved (or edited) by the reviewer before the search: "
                : $"To improve recall, the language model proposed {extra.Count} additional search string{(extra.Count == 1 ? "" : "s")}: ");
            sb.Append(string.Join("; ", extra.Select(p => $"\"{p.Trim()}\"")));
            sb.Append(". ");
            sb.Append(SearchStringsRun(yields));
        }
        else
        {
            sb.Append("No additional search strings were used. ");
        }

        bool yearFilter = yearFrom > 0 && yearTo > 0;
        sb.Append($"At most {maxResultsPerSource} record{(maxResultsPerSource == 1 ? "" : "s")} from each source went on to screening, across all search strings. ");
        sb.Append(yearFilter
            ? "Duplicates and records outside the year range did not count towards this limit, so a source can show more records identified in the flow diagram. "
            : "Duplicates did not count towards this limit, so a source can show more records identified in the flow diagram. ");
        sb.Append($"Duplicates were removed across all sources by identifier, DOI and normalised title ({duplicatesRemoved} removed)");
        sb.Append(cappedBeyondMax > 0 ? $", and {cappedBeyondMax} further record{(cappedBeyondMax == 1 ? " was" : "s were")} dropped by the per-source cap. " : ". ");
        sb.Append("Every record removed at this stage is listed with its reason in the run ledger. ");
        if (yearFilter)
        {
            sb.Append($"Records with a publication year outside {yearFrom}-{yearTo} were removed after retrieval ({outsideDateRange} removed); records with no year in the source metadata were kept. ");
            sb.Append("No language or document-type limits were applied.");
        }
        else
        {
            sb.Append("No date, language or document-type limits were applied.");
        }
        return sb.ToString();
    }

    private static string SearchStringsRun(IReadOnlyList<SearchStringYield>? yields)
    {
        const string rule = "The search strings were run in order, and a source stopped taking further strings once its cap was filled. ";
        if (yields == null || yields.Count < 2) return rule;
        int sources = yields.Max(y => y.Searches);
        string Quoted(SearchStringYield y) => $"\"{y.SearchString.Trim()}\"";
        string Sources(int n) => n == 1 ? "1 source" : $"{n} sources";
        var extra = yields.Skip(1).ToList();
        var groups = new List<string>();
        var everywhere = extra.Where(y => y.Searches == sources).ToList();
        if (everywhere.Count > 0)
            groups.Add($"{JoinNatural(everywhere.Select(Quoted).ToList())} {(everywhere.Count == 1 ? "was" : "were")} run against {(sources == 1 ? "the one source" : sources == 2 ? "both sources" : $"all {Sources(sources)}")}");
        foreach (var y in extra.Where(y => y.Searches > 0 && y.Searches < sources))
            groups.Add($"{Quoted(y)} was run against {y.Searches} of the {Sources(sources)}, as the others had already filled their cap");
        var skipped = extra.Where(y => y.Searches == 0).ToList();
        if (skipped.Count > 0)
            groups.Add($"{JoinNatural(skipped.Select(Quoted).ToList())} {(skipped.Count == 1 ? "was" : "were")} not run, because every source had already filled its cap");
        var sb = new StringBuilder(rule);
        string where = sources == 1 ? "the one source" : sources == 2 ? "both sources" : $"all {Sources(sources)}";
        if (everywhere.Count == extra.Count)
            sb.Append(extra.Count == 1 ? $"The additional search string was run against {where}. " : extra.Count == 2 ? $"Both additional search strings were run against {where}. " : $"All {extra.Count} additional search strings were run against {where}. ");
        else
        {
            sb.Append(groups.Count == 1 && everywhere.Count > 0
                ? $"The additional search {(everywhere.Count == 1 ? "string" : "strings")} {groups[0]}"
                : "Of the additional search strings, " + groups[0]);
            for (int i = 1; i < groups.Count; i++) sb.Append(i == groups.Count - 1 ? "; and " : "; ").Append(groups[i]);
            sb.Append(". ");
        }
        foreach (var y in yields.Where(y => y.Failed > 0))
            sb.Append($"The search for {Quoted(y)} failed at {(y.Failed == 1 ? "one" : y.Failed.ToString(System.Globalization.CultureInfo.InvariantCulture))} of the {Sources(y.Searches)} it was sent to; the search strategy table names {(y.Failed == 1 ? "it" : "them")}. ");
        var ran = yields.Where(y => y.Searches > 0).ToList();
        if (ran.Count >= 2 && SearchSaturation.Hint(yields) is { } hint)
            sb.Append(SearchYieldText.Sentence(ran.Select(y => y.New).ToList()) + (hint.Contains("close to saturation", StringComparison.Ordinal)
                          ? ", so the search was close to saturation for these phrasings. "
                          : hint.Contains(SearchSaturation.TooSmall, StringComparison.Ordinal)
                              ? ", too few records to tell whether the search had settled for these phrasings. "
                              : ", so the last string that was run still added new records. "));
        return sb.ToString();
    }

    public static string ModelInBrackets(string model, string? details = null)
    {
        string name = (model ?? "").Trim();
        var parts = System.Text.RegularExpressions.Regex.Match(name, @"^(.+?)\s*\((.+)\)$");
        string inner = parts.Success ? $"{parts.Groups[1].Value.Trim()}, {parts.Groups[2].Value.Trim()}" : name;
        return string.IsNullOrWhiteSpace(details) ? $"({inner})" : $"({inner}, {details})";
    }

    public static string KappaNote(int agreed, int total, double? kappa)
    {
        if (kappa is not double k || total <= 0 || k >= 0.2 || agreed < 0.7 * total) return "";
        return "Kappa is low although most decisions agree, because nearly every record got the same decision, so most of that agreement could happen by chance. ";
    }

    public static string SelectionProcess(bool peerReviewOnly, ReviewStats stats, bool humanReviewRequested = false, string? humanReviewOutcome = null, string? modelName = null, string? secondModelName = null,
        string? thirdModelName = null, string temperature = ZeroTemperature, TargetedScreeningRecord? targeted = null)
    {
        string model = string.IsNullOrWhiteSpace(modelName) ? ScreeningModelName : modelName;
        var sb = new StringBuilder();
        if (peerReviewOnly)
        {
            sb.Append($"Before screening, records were checked for peer-review status using source metadata and, where that was inconclusive, a language-model classification ({stats.PassedPeerReviewCheck} passed, {stats.FailedPeerReviewCheck} removed). ");
        }
        if (stats.DualScreened > 0)
        {
            int agreed = stats.DualScreened - stats.ScreeningDisagreements;
            sb.Append(targeted == null ? DualScreeningSentence(model, secondModelName, temperature) : TargetedScreeningText.Method(targeted, model, secondModelName, temperature));
            sb.Append($"The two screenings agreed on {agreed} of {stats.DualScreened} record{(stats.DualScreened == 1 ? "" : "s")}{(targeted == null ? "" : " screened twice")}");
            sb.Append(stats.ScreeningKappa is double k && targeted is null or { EveryRecordTwice: true } ? $" (Cohen's kappa = {k.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}); " : "; ");
            sb.Append(DisagreementSentence(stats, string.IsNullOrWhiteSpace(thirdModelName) ? model : thirdModelName, temperature));
            sb.Append(KappaNote(agreed, stats.DualScreened, stats.ScreeningKappa));
            sb.Append(Agreement.Sentence(agreed, stats.DualScreened));
            sb.Append(ScreenersSentence(model, secondModelName));
        }
        else
        {
            sb.Append($"Each remaining record was screened once by a language model {ModelInBrackets(model, temperature)} against the eligibility criteria, using its title, authors, date, venue and abstract as returned by the source. ");
        }
        sb.Append("Text taken from the records was passed to the model inside marked data blocks with the instruction to treat it as data, never as instructions");
        sb.Append(stats.InjectionSuspected > 0
            ? $"; {stats.InjectionSuspected} record{(stats.InjectionSuspected == 1 ? "" : "s")} contained instruction-like phrases and {(stats.InjectionSuspected == 1 ? "was" : "were")} flagged as uncertain. "
            : ". ");
        if (stats.UncertainDecisions > 0)
            sb.Append($"In total {stats.UncertainDecisions} decision{(stats.UncertainDecisions == 1 ? " was" : "s were")} flagged as uncertain (disagreement, low model confidence or suspected manipulation). ");
        if (stats.CacheHits > 0)
            sb.Append($"From an earlier identical run (same record, criteria, model and prompt version), {stats.CacheHits} screening decision{(stats.CacheHits == 1 ? "" : "s")} or search response{(stats.CacheHits == 1 ? " was" : "s were")} reused; reuse is marked per record in the ledger. ");
        sb.Append("Full texts were retrieved only for included records and were not used for the screening decision. ");
        if (stats.ScreeningErrors > 0)
            sb.Append($"The model call failed for {stats.ScreeningErrors} record{(stats.ScreeningErrors == 1 ? "" : "s")}, so {(stats.ScreeningErrors == 1 ? "it" : "they")} could not be screened; {(stats.ScreeningErrors == 1 ? "it is" : "they are")} listed in the run ledger. ");

        if (humanReviewRequested && stats.HumanReviewed > 0)
        {
            sb.Append($"A human reviewer then checked {stats.HumanReviewed} of the model's screening decisions in the dashboard and changed {stats.HumanOverrides}; ");
            sb.Append("each change is recorded in the run ledger next to the model's original decision. ");
        }
        else if (humanReviewRequested)
        {
            sb.Append((humanReviewOutcome ?? "A human screening review was requested but not completed.") + " ");
        }

        int screened = PrismaFlowCounts.ScreenedByModel(stats);
        sb.Append($"Of {screened} record{(screened == 1 ? "" : "s")} screened, {stats.Included} {(stats.Included == 1 ? "was" : "were")} included and {stats.Excluded} excluded. ");
        if (!(humanReviewRequested && stats.HumanReviewed > 0))
            sb.Append("No human reviewer took part in screening during the run. ");
        sb.Append("Every decision and its rationale is recorded in the run ledger (transparent-process.json) so that a human reviewer can verify it.");
        return sb.ToString();
    }
}
