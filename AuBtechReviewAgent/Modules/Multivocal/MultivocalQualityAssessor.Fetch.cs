using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// The first half of the quality step: keeping every page that is not kept yet, a number at once across all sites,
// before any model call. The model slots then never wait on the network, and a page that could not be fetched is on
// file as the reason its source was not assessed, with no model call. Each site is still paced by PageFetcher, so more
// slots only mean more sites at once, never more requests to one site. Stack Exchange questions are kept from the API
// first, many to a request, never from the site's pages (#453).
public sealed partial class MultivocalQualityAssessor
{
    public const int DefaultFetchParallelism = 16;

    private async Task<IReadOnlyDictionary<string, string>> KeepMissingAsync(Guid runId, string? editKey, IReadOnlyList<GreyRecord> records, IProgress<string>? progress)
    {
        var kept = _pages.Load(runId).Pages.Where(p => p.NotKept == null).Select(p => MultivocalSearcher.AddressKey(p.Url)).ToHashSet();
        var missing = records.Where(r => !kept.Contains(MultivocalSearcher.AddressKey(r.Url))).ToList();
        var failed = new ConcurrentDictionary<string, string>();
        int done = 0;

        var questions = missing.Where(r => MultivocalPages.StackExchangeQuestion(r) != null).ToList();
        if (questions.Count > 0)
        {
            await _pages.KeepStackExchangeAsync(runId, editKey, questions);
            done = questions.Count;
            progress?.Report($"{done} of {missing.Count} pages kept");
        }
        using var slots = new SemaphoreSlim(_fetchParallelism);
        await Task.WhenAll(missing.Except(questions).Select(async record =>
        {
            await slots.WaitAsync();
            try
            {
                await _pages.KeepAsync(runId, editKey, record.Url);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                failed[MultivocalSearcher.AddressKey(record.Url)] = $"the page could not be fetched ({ex.Message.Replace('\r', ' ').Replace('\n', ' ')})";
            }
            finally
            {
                slots.Release();
                progress?.Report($"{Interlocked.Increment(ref done)} of {missing.Count} pages kept");
            }
        }));
        return failed;
    }

    private static GreyQuality Unfetched(GreyRecord record, string why) => NotAssessed(new GreyQuality
    {
        Address = MultivocalSearcher.AddressKey(record.Url),
        Title = record.Title,
        Url = record.Url,
        Formal = record.Kind == MultivocalSearcher.FormalKind,
    }, why);
}
