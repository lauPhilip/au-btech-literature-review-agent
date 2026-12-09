using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace AuBtechReviewAgent;

// What the protocol, the method and the limitations say about a rapid run's search limits (step R4 of the rapid review,
// decision 0021, issue #1430), written in code from the request and the ledger, never by the model. The Cochrane rapid
// review guidance asks a review to justify its date limits (R3.3 to R3.5) and to report each restricted method with the
// bias it may bring (R24); PRISMA-RR adds the same for the report. The protocol states the limits before the search; the
// method gives what they removed; the limitations name each shortcut and its likely bias. The reviewer's reason for the
// years is quoted as their words, with its final full stop dropped so it fits the sentence; so is who the overview is for
// (PRISMA-RR item 3, #1460), as a second protocol line when it is given. Each text ends with a space
// when it is not empty, and is empty for any run that is not rapid.
public static class RapidLimitsText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Protocol(ReviewRequest request) => !RapidProfile.Applies(request) ? "" :
        $"- Rapid review limits, fixed in code (Cochrane rapid review guidance): publication years {request.YearFrom}–{request.YearTo}{Because(request.YearReason)}; " +
        $"English only, so a record whose source names another language is removed before screening and one whose source names none is kept; " +
        $"at least {RapidProfile.MinSources} databases and at most {RapidProfile.MaxRecordsPerSource} records from each; no citation chaining and no most-cited seed studies." +
        (string.IsNullOrWhiteSpace(request.Audience) ? "" : $"\n- Who the overview is for (the reviewer's words): “{request.Audience.Trim().TrimEnd('.')}”.");

    public static string Method(ReviewState state)
    {
        if (!RapidProfile.IsRapid(state.Method)) return "";
        var s = state.Stats;
        string text = $"As a rapid review, the search was limited to records published from {state.YearFrom} to {state.YearTo}{Because(state.YearReason)}, and to records in English. ";
        text += s.OtherLanguage == 0
            ? "No record was removed for its language"
            : $"{Records(s.OtherLanguage, true)} {(s.OtherLanguage == 1 ? "was" : "were")} removed before screening because {(s.OtherLanguage == 1 ? "its source names" : "their sources name")} another language";
        text += s.LanguageUnknown == 0 ? ". "
            : $", and {Records(s.LanguageUnknown, false)} whose source names no language {(s.LanguageUnknown == 1 ? "was" : "were")} kept. ";
        return text + "Citation chaining and the most-cited seed studies were not used. ";
    }

    public static string Limitations(ReviewState state)
    {
        if (!RapidProfile.IsRapid(state.Method)) return "";
        var shortcuts = new List<string>
        {
            $"the year range ({state.YearFrom} to {state.YearTo}) leaves out older and newer studies",
            "keeping English records only may leave out studies reported in other languages" + (state.Stats.LanguageUnknown > 0 ? ", although records with no language named were kept" : ""),
            $"taking at most {state.MaxResultsPerSource.ToString(Inv)} records from each of {Count(state.SelectedSources.Count - state.UnavailableSources.Count)} databases misses studies indexed only elsewhere or ranked lower",
            "without citation chaining, studies found only through the references of others are missed",
        };
        return $"This is a rapid review, and its shortcuts bring biases of their own: {string.Join("; ", shortcuts.Take(shortcuts.Count - 1))}; and {shortcuts[^1]}. ";
    }

    private static string Because(string? reason)
    {
        string r = (reason ?? "").Trim().TrimEnd('.').Trim();
        return r.Length == 0 ? "" : $" (the reviewer's reason: “{r}”)";
    }

    private static string Records(int n, bool sentenceStart) => n == 1 ? (sentenceStart ? "One record" : "one record") : $"{n.ToString(Inv)} records";

    private static string Count(int n) => n switch { 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", _ => n.ToString(Inv) };
}
