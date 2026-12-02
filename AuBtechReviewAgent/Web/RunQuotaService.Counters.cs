using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace AuBtechReviewAgent;

// Where the counters live: this instance's JSON file, or, with ConnectionStrings:Runs set (issue #851), the shared limit store, so
// every instance counts the same events. Every method is called under _gate, which orders the calls of this instance only; across instances
// a start takes its place with TryAddEvent, which checks the limit and adds in one step, so racing starts cannot overshoot a limit.
public partial class RunQuotaService
{
    private readonly ILimitStore? _shared;

    private int Count(string bucket, DateTime since) =>
        _shared != null ? _shared.Count(bucket, since)
        : _data.Events.TryGetValue(bucket, out var list) ? list.Count(t => t > since) : 0;

    /// <summary>The oldest event after <paramref name="since"/>, or the present time when there is none.</summary>
    private DateTime Oldest(string bucket, DateTime since) =>
        _shared != null ? _shared.Oldest(bucket, since) ?? _utcNow()
        : _data.Events.TryGetValue(bucket, out var events) && events.Any(t => t > since) ? events.Where(t => t > since).Min() : _utcNow();

    private void Add(string bucket, DateTime at)
    {
        if (_shared != null) { _shared.Add(bucket, at); return; }
        if (!_data.Events.TryGetValue(bucket, out var list)) _data.Events[bucket] = list = new List<DateTime>();
        list.Add(at);
    }

    /// <summary>Adds the event only while the bucket has fewer than <paramref name="limit"/> after <paramref name="since"/>. False when it is full.</summary>
    private bool TryAddEvent(string bucket, DateTime at, DateTime since, int limit)
    {
        if (_shared != null) return _shared.TryAdd(bucket, at, since, limit);
        if (Count(bucket, since) >= limit) return false;
        Add(bucket, at);
        return true;
    }

    private void Remove(string bucket, DateTime at)
    {
        if (_shared != null) { _shared.Remove(bucket, at); return; }
        if (_data.Events.TryGetValue(bucket, out var list)) list.Remove(at);
    }

    private QuotaFile Load()
    {
        try
        {
            if (File.Exists(_storagePath))
            {
                var loaded = JsonSerializer.Deserialize<QuotaFile>(File.ReadAllText(_storagePath));
                if (loaded != null && !string.IsNullOrEmpty(loaded.Secret))
                {
                    loaded.Events ??= new();
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.For<RunQuotaService>().LogWarning("Could not read {Path}, starting with empty counters: {Message}", _storagePath, ex.Message);
        }
        return new QuotaFile { Secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };
    }

    private void Save()
    {
        if (_shared != null)
        {
            try { _shared.Purge(_utcNow().AddDays(-2)); } // only the last two days are ever needed
            catch (Exception ex) { AppLog.For<RunQuotaService>().LogWarning("Could not purge old limit events ({Error}).", SharedDatabase.Describe(ex)); }
            return;
        }

        // Only the last two days are ever needed; drop the rest so the file stays small.
        DateTime cutoff = _utcNow().AddDays(-2);
        foreach (var key in _data.Events.Keys.ToList())
        {
            _data.Events[key].RemoveAll(t => t < cutoff);
            if (_data.Events[key].Count == 0) _data.Events.Remove(key);
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_storagePath)!);
            string tmp = _storagePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_data));
            File.Move(tmp, _storagePath, overwrite: true);
        }
        catch (Exception ex)
        {
            // Counting still works in memory; it just would not survive a restart.
            AppLog.For<RunQuotaService>().LogWarning("Could not write {Path}: {Message}", _storagePath, ex.Message);
        }
    }

    private class QuotaFile
    {
        public string Secret { get; set; } = "";
        public Dictionary<string, List<DateTime>> Events { get; set; } = new();
    }
}
