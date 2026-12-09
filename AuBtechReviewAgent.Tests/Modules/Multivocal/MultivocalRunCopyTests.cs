using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// Running a multivocal review again from a step (development only): the copy keeps the files of the steps before the
/// chosen one and the kept page texts, drops the chosen step's files and everything after, starts at the stage before
/// that step, brings the source's answers along for replay when it kept every one, and leaves the source run as it
/// was. New because no test covered copying a run folder.
/// </summary>
public class MultivocalRunCopyTests : IDisposable
{
    private readonly string _root = Path.Join(Path.GetTempPath(), "mlrcopy-" + Guid.NewGuid().ToString("N"));

    public void Dispose() => TestFolders.TryDelete(_root);

    private static readonly string[] StepFiles =
    {
        MultivocalSearcher.LedgerFile, MultivocalScreener.ScreeningFile, MultivocalPages.PagesFile, MultivocalQualityAssessor.QualityFile,
        MultivocalMapper.MapFile, MultivocalExtractor.ExtractionFile, MultivocalSynthesiser.SynthesisFile, MultivocalWriter.PaperFile,
        MultivocalWriter.AuditFile, MultivocalRunLog.CallsFile, RunStore.NotesFile,
    };

    private async Task<(RunStore Store, Guid RunId, string Key)> CheckedRun(string stage = MultivocalWriter.StageChecked, bool keepAll = true)
    {
        var store = new RunStore(_root);
        var (runId, key) = await new MultivocalPlanner(store).CreateAsync(MultivocalPlan.Example());
        string folder = store.FolderOf(runId);
        foreach (string file in StepFiles) File.WriteAllText(Path.Join(folder, file), "{}");
        var answers = new LlmAnswerLog(keepAll);
        answers.Answered("synthesis", "abc", "def", "an answer");
        answers.Rejected("synthesis", "a rejected answer", "a problem");
        await answers.WriteAsync(folder);
        Directory.CreateDirectory(Path.Join(folder, MultivocalPages.TextFolder));
        File.WriteAllText(Path.Join(folder, MultivocalPages.TextFolder, "page.txt"), "kept text");
        await RunHeader.WriteAsync(folder, store.LoadHeader(runId)! with { Stage = stage });
        return (store, runId, key);
    }

    [Theory]
    [InlineData("synthesis", MultivocalExtractor.StageExtracted, MultivocalExtractor.ExtractionFile, MultivocalSynthesiser.SynthesisFile)]
    [InlineData("writing", MultivocalSynthesiser.StageSynthesised, MultivocalSynthesiser.SynthesisFile, MultivocalWriter.PaperFile)]
    [InlineData("quality", MultivocalScreener.StageScreened, MultivocalScreener.ScreeningFile, MultivocalQualityAssessor.QualityFile)]
    public async Task TheCopyKeepsTheEarlierStepsAndStartsAtTheChosenOne(string step, string stage, string kept, string dropped)
    {
        var (store, from, key) = await CheckedRun();

        var (runId, newKey) = await MultivocalRunCopy.CopyAsync(store, from, key, step);

        string folder = store.FolderOf(runId);
        Assert.NotEqual(from, runId);
        Assert.True(store.CanEdit(runId, newKey));
        Assert.False(store.CanEdit(runId, key));
        Assert.Equal(stage, store.LoadHeader(runId)!.Stage);
        Assert.Equal("multivocal", store.LoadHeader(runId)!.Module);
        Assert.True(File.Exists(Path.Join(folder, kept)));
        Assert.True(File.Exists(Path.Join(folder, MultivocalSearcher.LedgerFile)));
        Assert.True(File.Exists(Path.Join(folder, RunStore.NotesFile)));
        Assert.Equal("kept text", File.ReadAllText(Path.Join(folder, MultivocalPages.TextFolder, "page.txt")));
        Assert.False(File.Exists(Path.Join(folder, dropped)));
        Assert.False(File.Exists(Path.Join(folder, MultivocalWriter.AuditFile)));
        Assert.False(File.Exists(Path.Join(folder, MultivocalRunLog.CallsFile)));
        Assert.False(File.Exists(Path.Join(folder, LlmAnswerLog.FileName)));
        Assert.Equal("an answer", Assert.Single(LlmAnswerLog.TryRead(folder, MultivocalRunner.ReplayFile), a => !a.Rejected).Answer);
        Assert.Equal(runId, new MultivocalPlanner(store).Load(runId)!.RunId);
        Assert.Equal(new MultivocalPlanner(store).Load(from)!.ProtocolSha256, new MultivocalPlanner(store).Load(runId)!.ProtocolSha256);
        var record = MultivocalRunCopy.Load(folder)!;
        Assert.Equal((from, MultivocalWriter.StageChecked, step), (record.From, record.FromStage, record.Step));

        Assert.Equal(MultivocalWriter.StageChecked, store.LoadHeader(from)!.Stage);
        Assert.True(File.Exists(Path.Join(store.FolderOf(from), dropped)));
        Assert.True(store.CanEdit(from, key));
    }

    [Fact]
    public async Task OnlyTheOwnerCanCopyAndOnlyFromAStepTheRunReached()
    {
        var (store, from, key) = await CheckedRun(MultivocalQualityAssessor.StageAssessed, keepAll: false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => MultivocalRunCopy.CopyAsync(store, from, "wrong key", "map"));
        await Assert.ThrowsAsync<ArgumentException>(() => MultivocalRunCopy.CopyAsync(store, from, key, "synthesis"));
        await Assert.ThrowsAsync<ArgumentException>(() => MultivocalRunCopy.CopyAsync(store, from, key, "no such step"));
        Assert.Equal(new[] { "screening", "quality", "map" }, MultivocalRunCopy.PointsFor(MultivocalQualityAssessor.StageAssessed).Select(p => p.Key));
        Assert.Empty(MultivocalRunCopy.PointsFor("Unknown"));
        var (copy, _) = await MultivocalRunCopy.CopyAsync(store, from, key, "map");
        Assert.Equal(MultivocalQualityAssessor.StageAssessed, store.LoadHeader(copy)!.Stage);
        Assert.False(File.Exists(Path.Join(store.FolderOf(copy), MultivocalRunner.ReplayFile)));
    }
}
