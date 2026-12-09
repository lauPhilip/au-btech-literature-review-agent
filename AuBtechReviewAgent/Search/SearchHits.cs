using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// How many matches each search string finds before a run starts (issue #1385), the second half of the help for a topic
// that finds too little (the first is the pause after screening, TopicReframe). Each string is sent once to each
// database with a page size of 1, and the total is read from the database's own answer (SearchTotals). The counts come
// from the databases, never from the model, and a count that fails or takes longer than Timeout is shown as not counted,
// never guessed. A string is near zero when every database that answered reports NearZero matches or fewer; a database
// that did not answer neither clears nor flags it. Relevance-ranked databases (OpenAlex, Semantic Scholar, Crossref)
// report large totals for almost any wording, so a high count is no promise of fit: the warning is only for next to
// nothing. The strings are counted one after another and the databases at once, so no database gets two calls at a time.
// The warning is written here, in code. Nothing is kept on file: the check happens before there is a run.
public sealed record SourceHits(string Key, string Source, int? Total, string? Error = null);

public sealed record StringHits(string SearchString, IReadOnlyList<SourceHits> Databases, bool NearZero);

public sealed record SearchHitCheck(IReadOnlyList<StringHits> Strings, string? Warning);

public static class SearchHits
{
    public const int NearZero = 10;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    public static int MaxStrings => ReviewInputGuard.MaxSearchStrings + 1;

    public static bool IsNearZero(IReadOnlyList<SourceHits> databases)
    {
        var counted = databases.Where(d => d.Total != null).ToList();
        return counted.Count > 0 && counted.All(d => d.Total <= NearZero);
    }

    public static string? Warning(IReadOnlyList<StringHits> strings)
    {
        var low = strings.Where(s => s.NearZero).ToList();
        if (low.Count == 0) return null;
        string which = low.Count == strings.Count
            ? strings.Count == 1 ? "Your search string finds" : "Every search string finds"
            : low.Count == 1 ? $"The search string \"{low[0].SearchString}\" finds" : $"{low.Count} of your {strings.Count} search strings find";
        return $"{which} next to nothing: {NearZero} matches or fewer in every database that answered. "
            + "The field may use other words for this subject. Try the words researchers use, or a broader phrase, and check again.";
    }

    public static async Task<SearchHitCheck> CountAsync(IReadOnlyList<(string Key, IAcademicSource Source)> sources, IEnumerable<string> strings, CancellationToken stop)
    {
        var result = new List<StringHits>();
        foreach (string text in strings.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxStrings))
        {
            var databases = await Task.WhenAll(sources.Select(s => CountOneAsync(s.Key, s.Source, text, stop)));
            result.Add(new StringHits(text, databases, IsNearZero(databases)));
        }
        return new SearchHitCheck(result, Warning(result));
    }

    public static async Task<SourceHits> CountOneAsync(string key, IAcademicSource source, string text, CancellationToken stop)
    {
        string name = SourceCatalog.Find(key)?.DisplayName ?? source.SourceName;
        stop.ThrowIfCancellationRequested();
        try
        {
            var fetch = source.FetchPapersAsync(text, 1);
            var finished = await Task.WhenAny(fetch, Task.Delay(Timeout, stop));
            stop.ThrowIfCancellationRequested();
            if (finished != fetch) return new SourceHits(key, name, null, $"not counted: no answer within {Timeout.TotalSeconds:0} seconds");
            await fetch;
            var raw = source.LastRawResponses;
            int? total = raw.Count > 0 ? SearchTotals.From(raw[0]) : null;
            return new SourceHits(key, name, total, total == null ? "not counted: the database gave no total" : null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new SourceHits(key, name, null, $"not counted: {LogText.Sanitize(ex.Message)}");
        }
    }
}
