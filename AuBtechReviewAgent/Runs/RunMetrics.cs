using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AuBtechReviewAgent;

// Quality and cost figures of one completed run, computed in code from the run's own files. Written to run-metrics.json
// in the run folder and appended to the metrics store, which outlives the run folder, so runs can be compared across
// app versions and settings. Holds no query text and no paper content. The property names are the JSON names of
// run-metrics.json and runs.jsonl and must not change. VerdictCounts adds up citation verdicts, each share rounded to
// four decimals.
//
// SchemaVersion is 2 since versions come from git tags (#105). Runs written with 1 were made before versioning: every
// build then called itself 1.0.0, so their version says nothing, and their files are kept as they are.
// ConfigFingerprint hashes the settings that shape the output (model, app version, synthesis options, run options);
// runs with the same value were produced the same way, so they can be compared directly. FlaggedNotLookedAt counts the
// uncertain decisions the reviewer never looked at (multivocal runs, #473) and is left out otherwise. Removed counts
// the citations the second repair pass removed as still not supported; they are not in CitationsFinal, and older files
// read 0. The self-check figures (Report/PaperSelfCheck.cs: how many of its thirteen checks passed, and the notes and
// faults it found) are null for a run made before the self-check, so a file never reads it as 0 faults.
//
// The grey literature figures are for multivocal runs only: the new sources each grey search added, the mean checklist
// points out of the checklist's maximum, and the extracted values the support check left out because their quote did
// not say what the value claims. The effort figures of issue #414 are null in lines written before it: input tokens
// include the cached ones, output tokens include the reasoning ones, and the summed call minutes can exceed the run's
// duration because calls run side by side. CostByModel groups by the model the call was sent to: a failed call has no
// reported model, and the provider may report a dated name. ReviewType ("systematic" or "multivocal", issue #415) is
// null in older lines, where Type reads it from the setting Module. Timeline is the run's timeline from its call log
// (Runs/RunTimeline.cs, #1035), left out of lines whose calls have no end times.
public class VerdictCounts
{
    public int Total { get; set; }
    public int Supported { get; set; }
    public int PartiallySupported { get; set; }
    public int NotSupported { get; set; }
    public int InsufficientEvidence { get; set; }
    public int Unverifiable { get; set; }

    public double SupportedShare => Share(Supported);
    public double PartialShare => Share(PartiallySupported);
    public double NotSupportedShare => Share(NotSupported);
    public double InsufficientShare => Share(InsufficientEvidence);
    public double UnverifiableShare => Share(Unverifiable);
    private double Share(int n) => Total == 0 ? 0 : Math.Round((double)n / Total, 4);

    public static VerdictCounts From(IEnumerable<string> verdicts)
    {
        var list = verdicts.ToList();
        return new VerdictCounts
        {
            Total = list.Count,
            Supported = list.Count(v => v == CitationSupportChecker.Supported),
            PartiallySupported = list.Count(v => v == CitationSupportChecker.Partial),
            NotSupported = list.Count(v => v == CitationSupportChecker.NotSupported),
            InsufficientEvidence = list.Count(v => v == CitationSupportChecker.InsufficientEvidence),
            Unverifiable = list.Count(v => v == CitationSupportChecker.Unverifiable),
        };
    }
}

public partial class RunMetrics
{
    public int SchemaVersion { get; set; } = 2;
    public string RunId { get; set; } = "";
    public string CompletedUtc { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public string Model { get; set; } = "";

    public string ConfigFingerprint { get; set; } = "";
    public string QueryHash { get; set; } = "";
    public Dictionary<string, string> Settings { get; set; } = new();

    public int Identified { get; set; }
    public int DuplicatesRemoved { get; set; }
    public int Screened { get; set; }
    public int Included { get; set; }
    public double? ScreeningKappa { get; set; }
    public int UncertainDecisions { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? FlaggedNotLookedAt { get; set; }
    public int? ScreenedTwice { get; set; }
    public int? ScreeningAgreed { get; set; }
    public int FullTextRetrieved { get; set; }
    public double FullTextShare { get; set; }

    public int KeyFindings { get; set; }
    public double VerifiedFindingShare { get; set; }
    public int ExtractionErrors { get; set; }

    public bool ThematicSynthesisUsed { get; set; }
    public string? FallbackReason { get; set; }
    public int Themes { get; set; }
    public int Codes { get; set; }
    public double AnchoredCodeShare { get; set; }
    public int StudiesCoded { get; set; }
    public int StudiesUncoded { get; set; }
    public double? CodingKappa { get; set; }

    public int StudiesCited { get; set; }
    public double CoverageShare { get; set; }

    public VerdictCounts CitationsInitial { get; set; } = new();
    public VerdictCounts CitationsFinal { get; set; } = new();
    public Dictionary<string, VerdictCounts> CitationsBySection { get; set; } = new();
    public Dictionary<string, VerdictCounts> CitationsByEvidence { get; set; } = new();
    public Dictionary<string, VerdictCounts> CitationsByPapersInSentence { get; set; } = new();
    public int SecondChecked { get; set; }
    public int SecondCheckAgreed { get; set; }
    public int UpgradedBySecondCheck { get; set; }
    public int Repaired { get; set; }

    public int Removed { get; set; }
    public int OutsideTheme { get; set; }
    public int InvalidMarkersStripped { get; set; }

    public int? SelfCheckPassed { get; set; }
    public int? SelfCheckNotes { get; set; }
    public int? SelfCheckFaults { get; set; }

    public int SynthesisWords { get; set; }
    public int DiscussionWords { get; set; }
    public int Sentences { get; set; }
    public double CitedSentenceShare { get; set; }
    public double CitationsPer100Words { get; set; }
    public double MultiPaperSentenceShare { get; set; }

    public Dictionary<string, int> SourcesBySearch { get; set; } = new();

    public double? MeanQualityPoints { get; set; }

    public double? MaxQualityPoints { get; set; }

    public int ValuesRejected { get; set; }

    public int LlmCalls { get; set; }
    public int LlmRetries { get; set; }
    public int LlmFailures { get; set; }
    public long Tokens { get; set; }
    public double DurationMinutes { get; set; }
    public Dictionary<string, StageCost> CostByStage { get; set; } = new();

    public long? InputTokens { get; set; }

    public long? CachedInputTokens { get; set; }

    public long? OutputTokens { get; set; }

    public long? ReasoningTokens { get; set; }

    public double? LlmMinutes { get; set; }

    public int? CallsWithoutUsage { get; set; }

    public Dictionary<string, StageCost>? CostByModel { get; set; }

    public string? ReviewType { get; set; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RunTimeline? Timeline { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string Type => ReviewType ?? (Settings.TryGetValue("Module", out var module) && module == "multivocal" ? "multivocal" : "systematic");

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsMultivocal => Type == "multivocal";

    [System.Text.Json.Serialization.JsonIgnore]
    public bool BeforeVersioning => SchemaVersion < 2;

    public string ShortVersion => BeforeVersioning
        ? (ToolVersion.ShortCommit(AppVersion) is { } commit ? $"before versioning ({commit})" : "before versioning")
        : ToolVersion.Display(AppVersion);

    public static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant()[..12];

    private static int Words(string? text) => string.IsNullOrWhiteSpace(text) ? 0 : Regex.Matches(text, @"\S+").Count;

    public static long TokensIn(string? usageJson) => LlmUsage.Parse(usageJson).Total;

    public void AddCost(IReadOnlyList<LlmCallRecord> calls)
    {
        var all = StageCost.Of(calls);
        LlmCalls = all.Calls;
        LlmRetries = all.Retries ?? 0;
        LlmFailures = all.Failures ?? 0;
        Tokens = all.Tokens;
        InputTokens = all.InputTokens;
        CachedInputTokens = all.CachedInputTokens;
        OutputTokens = all.OutputTokens;
        ReasoningTokens = all.ReasoningTokens;
        CallsWithoutUsage = all.CallsWithoutUsage;
        LlmMinutes = Math.Round(calls.Sum(c => c.DurationMs) / 60000.0, 1);
        CostByStage = calls.GroupBy(c => c.Stage).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => StageCost.Of(g));
        CostByModel = calls.GroupBy(c => string.IsNullOrEmpty(c.ModelRequested) ? "unknown" : c.ModelRequested)
            .OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => StageCost.Of(g));
        Timeline = RunTimeline.OrNull(calls);
    }
}
