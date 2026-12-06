using System;
using System.Collections.Generic;
using System.Linq;

namespace AuBtechReviewAgent;

// Where limit counters are kept when several instances share them (issue #851), and MemoryLimitStore, the same store in
// this instance's memory: the fake for tests, and what one instance uses without a database. A bucket is a short name
// made from an HMAC (see ApiKeyFingerprint, RunQuotaService), never a key or an address. Events are kept only as long
// as their window and are then purged; nothing here is user data. Times are UTC and come from the caller, so a test
// sets its own clock.
//
// Count and Oldest look only at events after the given time (exclusive); Oldest is null when there is none. TryAdd
// counts an event only while the bucket has fewer than the limit, and is false when it is full. Remove takes one event
// at exactly this time back (a refund). Hit is a fixed-window counter: it counts one hit in the window that starts at
// the given time and returns the count in that window, this hit included; a hit in a newer window starts the count
// again at 1. Purge forgets events at or before the time, and counters whose window started at or before it.
public interface ILimitStore
{
    int Count(string bucket, DateTime since);

    DateTime? Oldest(string bucket, DateTime since);

    void Add(string bucket, DateTime at);

    bool TryAdd(string bucket, DateTime at, DateTime since, int limit);

    bool Remove(string bucket, DateTime at);

    int Hit(string bucket, DateTime windowStart);

    void Purge(DateTime before);
}

public sealed class MemoryLimitStore : ILimitStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, List<DateTime>> _events = new();
    private readonly Dictionary<string, (int Count, DateTime Start)> _counters = new();

    public int Count(string bucket, DateTime since)
    {
        lock (_gate) return _events.TryGetValue(bucket, out var list) ? list.Count(t => t > since) : 0;
    }

    public DateTime? Oldest(string bucket, DateTime since)
    {
        lock (_gate)
        {
            if (!_events.TryGetValue(bucket, out var list)) return null;
            var inside = list.Where(t => t > since).ToList();
            return inside.Count == 0 ? null : inside.Min();
        }
    }

    public void Add(string bucket, DateTime at)
    {
        lock (_gate) AddLocked(bucket, at);
    }

    public bool TryAdd(string bucket, DateTime at, DateTime since, int limit)
    {
        lock (_gate)
        {
            int used = _events.TryGetValue(bucket, out var list) ? list.Count(t => t > since) : 0;
            if (used >= limit) return false;
            AddLocked(bucket, at);
            return true;
        }
    }

    public bool Remove(string bucket, DateTime at)
    {
        lock (_gate) return _events.TryGetValue(bucket, out var list) && list.Remove(at);
    }

    public int Hit(string bucket, DateTime windowStart)
    {
        lock (_gate)
        {
            int count = _counters.TryGetValue(bucket, out var current) && current.Start == windowStart ? current.Count + 1 : 1;
            _counters[bucket] = (count, windowStart);
            return count;
        }
    }

    public void Purge(DateTime before)
    {
        lock (_gate)
        {
            foreach (string bucket in _events.Keys.ToList())
            {
                _events[bucket].RemoveAll(t => t <= before);
                if (_events[bucket].Count == 0) _events.Remove(bucket);
            }
            foreach (string bucket in _counters.Where(c => c.Value.Start <= before).Select(c => c.Key).ToList()) _counters.Remove(bucket);
        }
    }

    private void AddLocked(string bucket, DateTime at)
    {
        if (!_events.TryGetValue(bucket, out var list)) _events[bucket] = list = new List<DateTime>();
        list.Add(at);
    }
}
