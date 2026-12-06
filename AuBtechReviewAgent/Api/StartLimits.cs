using System;
using System.Collections.Generic;

namespace AuBtechReviewAgent;

// How many reviews one key and one address may start in an hour (Quota:OwnKeyRunsPerHour; 0 means no limit). A start
// counts against both, or against neither: both counters are looked at before either is taken, so a start refused for
// its address does not use up one of its key's starts (issue #856). When another start takes the last place between the
// look and the take, this one gives back what it took. The counters live in the shared limit store when there is one
// (issue #851). A refusal says how long to wait.
public sealed class StartLimits(ILimitStore store, ApiKeyFingerprint fingerprint, int perHour)
{
    private static readonly TimeSpan Window = TimeSpan.FromHours(1);

    public bool TryTake(string mistralKey, string clientAddress, out TimeSpan wait)
    {
        wait = TimeSpan.Zero;
        if (perHour <= 0) return true;
        var buckets = new[] { "starts:key:" + fingerprint.Of(mistralKey), "starts:address:" + fingerprint.OfAddress(clientAddress) };
        var now = DateTime.UtcNow;
        var since = now - Window;
        foreach (string bucket in buckets)
        {
            if (store.Count(bucket, since) < perHour) continue;
            wait = (store.Oldest(bucket, since) is { } oldest ? oldest + Window - now : Window);
            if (wait < TimeSpan.FromSeconds(1)) wait = TimeSpan.FromSeconds(1);
            return false;
        }
        var taken = new List<string>();
        foreach (string bucket in buckets)
        {
            if (store.TryAdd(bucket, now, since, perHour)) { taken.Add(bucket); continue; }
            foreach (string done in taken) store.Remove(done, now);
            wait = Window;
            return false;
        }
        return true;
    }
}
