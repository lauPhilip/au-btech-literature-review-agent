using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// Append-only store of run metrics: one JSON object per line in runs.jsonl. It lives outside the run folders, so it is
// not removed by the run clean-up, and it holds no query text or paper content. MetricsOptions is the "Metrics" section
// of appsettings.json; a relative folder is resolved against the content root, and the optional price table is off when
// empty (issues #414, #504).
//
// The parsed file is kept until its length or write time changes (issue #306), so a page view does not parse it again,
// and a new run changes both, so it shows at once. Callers get a new list each time and must not change the runs in it,
// which are shared. A damaged line (for example from an interrupted write) is skipped so the rest stays readable. The
// systematic and the multivocal runs are read apart, so the figures of the two kinds of review are never mixed. A run
// that made model calls and had every one fail is left out (issue #983): such runs now end Failed and are never stored,
// but runs 6a2ef2d5, d1b43deb, af89469e and cdcc827d were stored as complete before that, with an expired key.
public class MetricsOptions
{
    public bool Enabled { get; set; } = true;

    public string Folder { get; set; } = Path.Join("App_Data", "metrics");

    public MetricsPrices Prices { get; set; } = new();
}

public class RunMetricsStore
{
    private readonly MetricsOptions _options;
    private readonly string _file;
    private static readonly object Lock = new();
    private static ILogger _log => AppLog.For<RunMetricsStore>();
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    public RunMetricsStore(MetricsOptions options, string contentRoot)
    {
        _options = options;
        string folder = Path.IsPathRooted(options.Folder) ? options.Folder : Path.Join(contentRoot, options.Folder);
        _file = Path.Join(folder, "runs.jsonl");
    }

    public static RunMetricsStore Disabled { get; } = new(new MetricsOptions { Enabled = false }, Path.GetTempPath());

    public bool Enabled => _options.Enabled;
    public string FilePath => _file;

    public MetricsPrices Prices => _options.Prices;

    public void Append(RunMetrics metrics)
    {
        if (!_options.Enabled) return;
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                File.AppendAllText(_file, JsonSerializer.Serialize(metrics, Json) + "\n");
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning("Run metrics not stored: {Message}", ex.Message);
        }
    }

    private (long Length, DateTime Written, RunMetrics[] Runs)? _parsed;

    public List<RunMetrics> ReadAll(bool multivocal = false)
    {
        if (!_options.Enabled) return new List<RunMetrics>();
        return Parsed().Where(m => m.IsMultivocal == multivocal && !NoModelCallWorked(m)).OrderBy(m => m.CompletedUtc, StringComparer.Ordinal).ToList();
    }

    public static bool NoModelCallWorked(RunMetrics m) => m.LlmCalls > 0 && m.LlmFailures >= m.LlmCalls;

    private RunMetrics[] Parsed()
    {
        lock (Lock)
        {
            var info = new FileInfo(_file);
            if (!info.Exists) return Array.Empty<RunMetrics>();
            if (_parsed is { } kept && kept.Length == info.Length && kept.Written == info.LastWriteTimeUtc) return kept.Runs;

            var runs = Parse(File.ReadAllLines(_file));
            _parsed = (info.Length, info.LastWriteTimeUtc, runs);
            return runs;
        }
    }

    private RunMetrics[] Parse(string[] lines)
    {
        var list = new List<RunMetrics>(lines.Length);
        int skipped = 0;
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try { if (JsonSerializer.Deserialize<RunMetrics>(line) is { } m) list.Add(m); }
            catch (JsonException)
            {
                skipped++;
            }
        }
        if (skipped > 0) _log.LogWarning("Skipped {Count} unreadable line(s) in {File}", skipped, _file);
        return list.ToArray();
    }
}
