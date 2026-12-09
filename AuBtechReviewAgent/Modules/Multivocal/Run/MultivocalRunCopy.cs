using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace AuBtechReviewAgent;

// Running a multivocal review again from one of its steps, for development only (the page offers it where the module
// is a preview, which is Development). A full run takes hours, so a change to a late step, such as the synthesis or
// the writing, is tried on a copy of a finished or stopped run: the copy gets a new run id and edit key, keeps the
// files of every step before the chosen one, the kept page texts and full texts (so nothing is fetched again) and the
// reviewer's notes, and drops the files of the chosen step and every step after it. Its stage is set to the one just
// before that step, so the runner starts there. The source run is never changed, so the two can be compared.
//
// The copy's call log, timeline, metrics and kept answers start empty, so they show only what the rerun cost. The plan
// file gets the new run id; the protocol and the earlier steps' files keep the source run's id, since they were made
// there, and run-copy.json says where the copy came from. A step can be chosen only once the source run has reached it.
// When the source run kept every answer, they come along as replay-answers.json.gz (MultivocalRunner.Replay.cs), so the
// copy asks the model only for prompts that changed (#1396).
public sealed record MultivocalRestartPoint(string Key, string Label, string StageBefore, IReadOnlyList<string> Files);

public sealed record MultivocalRunCopyRecord(Guid From, string FromStage, string Step, DateTime CopiedUtc);

public static class MultivocalRunCopy
{
    public const string FileName = "run-copy.json";

    public static IReadOnlyList<MultivocalRestartPoint> Points { get; } = new[]
    {
        new MultivocalRestartPoint("screening", "Screening", MultivocalSearcher.StageSearched, new[] { MultivocalScreener.ScreeningFile }),
        new MultivocalRestartPoint("quality", "Quality scoring", MultivocalScreener.StageScreened, new[] { MultivocalQualityAssessor.QualityFile }),
        new MultivocalRestartPoint("map", "The map", MultivocalQualityAssessor.StageAssessed, new[] { MultivocalMapper.MapFile }),
        new MultivocalRestartPoint("extraction", "Extraction", MultivocalMapper.StageMapped, new[] { MultivocalExtractor.ExtractionFile }),
        new MultivocalRestartPoint("synthesis", "Synthesis", MultivocalExtractor.StageExtracted,
            new[] { MultivocalSynthesiser.SynthesisFile, ReferenceEnrichmentFile.FileName, ReferenceRealityFile.FileName }),
        new MultivocalRestartPoint("writing", "Writing and citation check", MultivocalSynthesiser.StageSynthesised,
            new[] { GreyReferences.BibFile, GreyReferences.RisFile, GreyReferences.ScreenedFile, MultivocalWriter.PaperFile, MultivocalWriter.OutlineFile,
                MultivocalWriter.PeerReviewFile, MultivocalWriter.AuditFile, PaperSelfCheckFile.FileName, MultivocalReporter.ReportFile }),
    };

    public static IReadOnlyList<string> Stages { get; } = new[]
    {
        MultivocalPlanner.StagePlanned, MultivocalSearcher.StageSearching, MultivocalSearcher.StageSearched, MultivocalScreener.StageScreening,
        MultivocalScreener.StageScreened, MultivocalQualityAssessor.StageAssessing, MultivocalQualityAssessor.StageAssessed, MultivocalMapper.StageMapping,
        MultivocalMapper.StageMapped, MultivocalExtractor.StageExtracting, MultivocalExtractor.StageExtracted, MultivocalSynthesiser.StageSynthesised,
        MultivocalWriter.StageWriting, MultivocalWriter.StageWritten, MultivocalWriter.StageChecking, MultivocalWriter.StageChecked,
    };

    private static readonly string[] NeverCopied =
    {
        RunStore.OwnerFile, RunHeader.FileName, MultivocalPlanner.PlanFile, FileName, MultivocalRunLog.CallsFile, MultivocalRunLog.MetricsFile,
        RunTimeline.FileName, RunStepFile.FileName, LlmAnswerLog.FileName, MultivocalRunner.ReplayFile,
    };

    public static IReadOnlyList<MultivocalRestartPoint> PointsFor(string? stage)
    {
        int reached = Stages.ToList().IndexOf(stage ?? "");
        return reached < 0 ? Array.Empty<MultivocalRestartPoint>() : Points.Where(p => Stages.ToList().IndexOf(p.StageBefore) <= reached).ToList();
    }

    public static MultivocalRunCopyRecord? Load(string folder)
    {
        string path = Path.Join(folder, FileName);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<MultivocalRunCopyRecord>(File.ReadAllText(path)); }
        catch (JsonException) { return null; }
    }

    public static async Task<(Guid RunId, string EditKey)> CopyAsync(RunStore runs, Guid from, string? editKey, string step)
    {
        if (!runs.CanEdit(from, editKey)) throw new InvalidOperationException("Only the browser that planned this run can run it again.");
        var header = runs.LoadHeader(from);
        if (header is not { Module: "multivocal" }) throw new InvalidOperationException("Only a multivocal run can be run again from a step.");
        var point = PointsFor(header.Stage).FirstOrDefault(p => p.Key == step)
            ?? throw new ArgumentException($"The run has not reached the step \"{step}\", so it cannot be run again from there.");

        var dropped = Points.SkipWhile(p => p.Key != point.Key).SelectMany(p => p.Files).Concat(NeverCopied).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string source = runs.FolderOf(from);
        var runId = Guid.NewGuid();
        string newKey = runs.ClaimRun(runId);
        string folder = runs.FolderOf(runId);
        CopyFolder(source, folder, dropped);
        if (KeptEveryAnswer(source))
            File.Copy(Path.Join(source, LlmAnswerLog.FileName), Path.Join(folder, MultivocalRunner.ReplayFile));

        var plan = JsonNode.Parse(await File.ReadAllTextAsync(Path.Join(source, MultivocalPlanner.PlanFile)))!;
        plan["RunId"] = runId.ToString();
        await SafeFile.WriteAllTextAsync(Path.Join(folder, MultivocalPlanner.PlanFile), plan.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        var copied = new MultivocalRunCopyRecord(from, header.Stage, point.Key, DateTime.UtcNow);
        await SafeFile.WriteAllTextAsync(Path.Join(folder, FileName), JsonSerializer.Serialize(copied, new JsonSerializerOptions { WriteIndented = true }));
        await RunHeader.WriteAsync(folder, new RunHeader(runId, header.Module, header.Card, DateTime.UtcNow, point.StageBefore));
        return (runId, newKey);
    }

    private static bool KeptEveryAnswer(string folder)
    {
        try { return LlmAnswerLog.Read(folder) is { Kept: LlmAnswerLog.KeptAll }; }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or IOException) { return false; }
    }

    private static void CopyFolder(string source, string target, IReadOnlySet<string> dropped)
    {
        foreach (string file in Directory.EnumerateFiles(source))
        {
            string name = Path.GetFileName(file);
            if (!dropped.Contains(name)) File.Copy(file, Path.Join(target, name), overwrite: false);
        }
        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            string inner = Path.Join(target, Path.GetFileName(directory));
            Directory.CreateDirectory(inner);
            CopyFolder(directory, inner, new HashSet<string>());
        }
    }
}
