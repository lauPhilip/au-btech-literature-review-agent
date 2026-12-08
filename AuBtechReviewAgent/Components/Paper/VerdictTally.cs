using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AuBtechReviewAgent;

// How many citations got each of the five verdicts, for the stacked verdict bar (Components/Paper/VerdictBar.razor),
// and how many the second repair pass removed (issue #234), counted on their own so none disappears silently. Checked
// is every citation but the removed, as the methods text counts them; Flagged is partly or not supported, the ones a
// reader should look at. The Done card and the report both count from citation-audit.json with the reader's edits
// applied (ForRun), so they never disagree (the run page once said 109 citations checked, the report 113); the run's
// figures are the fall-back for a run without a readable audit, and the failed read is logged at debug level. The
// sentence for screen readers names abstract only, unverifiable and removed only when present. Outcome is the Done card's
// sentence under the bar: it says every citation is backed only when none is abstract only or unverifiable (#1284).
public readonly record struct VerdictTally(int Supported, int Partly, int NotSupported, int AbstractOnly, int Unverifiable, int Removed = 0)
{
    public int Total => Supported + Partly + NotSupported + AbstractOnly + Unverifiable + Removed;

    public int Checked => Total - Removed;

    public int Flagged => Partly + NotSupported;

    public static VerdictTally From(ReviewStats s) => new(
        s.CitationsSupported, s.CitationsPartiallySupported, s.CitationsNotSupported,
        s.CitationsInsufficientEvidence, s.CitationsUnverifiable, s.CitationsRemoved);

    public static VerdictTally From(IEnumerable<CitationSupportResult> checks, int removed = 0)
    {
        var list = checks as IReadOnlyCollection<CitationSupportResult> ?? checks.ToList();
        int Count(string verdict) => list.Count(c => c.Verdict == verdict);
        return new(
            Count(CitationSupportChecker.Supported), Count(CitationSupportChecker.Partial), Count(CitationSupportChecker.NotSupported),
            Count(CitationSupportChecker.InsufficientEvidence), list.Count - Count(CitationSupportChecker.Supported) - Count(CitationSupportChecker.Partial)
                - Count(CitationSupportChecker.NotSupported) - Count(CitationSupportChecker.InsufficientEvidence), removed);
    }

    public static VerdictTally ForRun(string folder, ReviewStats? fallback)
    {
        string path = Path.Join(folder, "citation-audit.json");
        if (File.Exists(path))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("SupportChecks", out var checks))
                {
                    var audit = JsonSerializer.Deserialize<List<CitationSupportResult>>(checks.GetRawText()) ?? new();
                    int removed = doc.RootElement.TryGetProperty("RemovedCitations", out var gone) && gone.ValueKind == JsonValueKind.Array ? gone.GetArrayLength() : 0;
                    return From(ReportEdits.Checks(audit, ReportEditLog.Load(folder)), removed);
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException)
            {
                AppLog.For<VerdictTally>().LogDebug("Could not read the citation audit, so the run's figures are used: {Error}", ex.GetType().Name);
            }
        }
        return fallback == null ? default : From(fallback);
    }

    public string Outcome()
    {
        if (Flagged > 0)
            return $"{Flagged} {(Flagged == 1 ? "citation is" : "citations are")} only partly or not supported. They stay in the report, marked, so you can judge them.";
        int unconfirmed = AbstractOnly + Unverifiable;
        return unconfirmed == 0
            ? "Every checked citation is backed by a passage in the paper it cites."
            : unconfirmed == 1
                ? $"{Supported} of {Checked} are backed by a passage in the paper they cite. The other one could not be confirmed from the text available and is marked, so you can judge it."
                : $"{Supported} of {Checked} are backed by a passage in the paper they cite. The other {unconfirmed} could not be confirmed from the text available and are marked, so you can judge them.";
    }

    public string Sentence(int? total = null)
    {
        var parts = new List<string>
        {
            $"{Supported} supported",
            $"{Partly} partly supported",
            $"{NotSupported} not supported",
        };
        if (AbstractOnly > 0) parts.Add($"{AbstractOnly} abstract only");
        if (Unverifiable > 0) parts.Add($"{Unverifiable} could not be verified");
        if (Removed > 0) parts.Add($"{Removed} removed");
        return $"Of {total ?? Total} citations: " + string.Join(", ", parts) + ".";
    }
}
