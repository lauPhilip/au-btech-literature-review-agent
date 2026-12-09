using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace AuBtechReviewAgent;

// The run's files and its working data. RunContext holds what a run needs that is not part of the ledger: the full paper
// records and their text, the token cancelled when the owner cancels, the ids, DOIs and normalised titles seen so far
// for duplicate detection across all sources and citation chaining, the pairs of both screening prompts' results for
// Cohen's kappa, and the search passes done (updated from parallel source tasks) and planned. A waiting run shows its
// place in line, its ledger marks when it began to wait (#1331), and a cancelled one leaves the line. The ledger is
// written through SafeFile, so a dashboard never reads
// half a file. Runs cannot survive an app restart (IIS recycles the app pool on idle and on a schedule), so at startup
// any ledger still in a working stage is marked "Interrupted" instead of spinning forever; the takeover of a run whose
// instance stopped answering (#851) does the same. Neither can resume the run, since its model key was never stored.
// The ledger may be behind, so the step saved on its own (#981) and the memory when it began (#980) are read back first.
// Anyone with the run link can open a run, but only the browser that started it, with its edit key, can delete it, and
// never while it is active. protocol.md is written before the search, and its fingerprint is recorded in the ledger.
public partial class PrismaReviewEngine
{
    private sealed class RunContext
    {
        public required Guid RunId { get; init; }
        public required ReviewRequest Request { get; init; }
        public required ReviewState State { get; init; }
        public required RecordingChatCompletionService Chat { get; init; }
        public required string Workspace { get; init; }
        public CancellationToken Stop { get; init; }
        public List<IAcademicSource> Sources { get; } = new();
        public Dictionary<string, AcademicPaper> Papers { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, List<DocumentChunk>> Chunks { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, string> SeenIds { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SeenDois { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SeenTitles { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, HashSet<string>> SeenFamilies { get; } = new(StringComparer.Ordinal);
        public AbstractCopies AbstractCopies { get; } = new();

        public Dictionary<string, Slot> Slots { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<(bool First, bool Second)> DualPairs { get; } = new();

        public EarlierVersion? Earlier { get; set; }
        public int SearchPassesDone;
        public int SearchPassesTotal;
    }

    private async Task PublishAsync(RunContext ctx)
    {
        await SaveStateAsync(ctx.RunId, ctx.State);
        OnProgressUpdated?.Invoke(ctx.RunId, ctx.State.Stats);
    }

    private async Task<IDisposable> AcquireSlotAsync(RunContext ctx)
    {
        var acquire = Coordinator.AcquireSlotAsync(ctx.RunId, ctx.Stop);
        string stageBefore = ctx.State.Stats.ProcessingStage;
        if (!acquire.IsCompleted) MemoryReading.Mark(ctx.State, MemoryReading.Queued);
        while (!acquire.IsCompleted)
        {
            int position = Coordinator.QueuePosition(ctx.RunId);
            if (position > 0 && (position != ctx.State.Stats.QueuePosition || ctx.State.Stats.ProcessingStage != RunStages.StageQueued))
            {
                ctx.State.Stats.QueuePosition = position;
                ctx.State.Stats.ProcessingStage = RunStages.StageQueued;
                await PublishAsync(ctx);
            }
            await Task.WhenAny(acquire, Task.Delay(1000));
        }
        if (ctx.State.Stats.QueuePosition != 0)
        {
            ctx.State.Stats.QueuePosition = 0;
            ctx.State.Stats.ProcessingStage = stageBefore;
        }
        return await acquire;
    }

    public int MarkInterruptedRuns()
    {
        string store = WorkspaceRoot;
        if (!Directory.Exists(store)) return 0;
        int marked = 0;
        foreach (var dir in Directory.GetDirectories(store))
        {
            if (!Guid.TryParseExact(Path.GetFileName(dir), "N", out var runId) || IsRunActive(runId)) continue;
            if (MarkInterrupted(runId, "The server restarted while this run was in progress, so it could not finish. Please start it again.")) marked++;
        }
        return marked;
    }

    public bool MarkInterrupted(Guid runId, string message)
    {
        var state = LoadState(runId);
        if (state == null || RunStages.IsFinishedStage(state.Stats.ProcessingStage) || state.Stats.ProcessingStage == "Idle") return false;
        RunStepFile.ApplyTo(GetWorkspaceFolderPath(runId), state.Stats);
        if (RunStepFile.LastMemory(GetWorkspaceFolderPath(runId)) is { } memory && !state.MemoryReadings.Contains(memory))
            state.MemoryReadings = MemoryReading.Append(state.MemoryReadings, memory);
        string? step = state.Stats.ProcessingStage == RunStages.StageQueued ? null : RunStepFile.StepTitle(state.Stats, state.Stats.ProcessingStage);
        state.Stats.ProcessingStage = RunStages.StageInterrupted;
        state.Stats.QueuePosition = 0;
        state.FailureMessage = step == null ? message : $"{message} It stopped at the {step} step.";
        state.CompletedUtc = DateTime.UtcNow;
        try
        {
            File.WriteAllText(GetStateFilePath(runId), JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
            string dir = Path.Join(WorkspaceRoot, runId.ToString("N"));
            string headerPath = Path.Join(dir, RunHeader.FileName);
            if (File.Exists(headerPath) && RunHeader.Read(dir, runId) is { } header)
                File.WriteAllText(headerPath, (header with { Stage = RunStages.StageInterrupted, CompletedUtc = state.CompletedUtc }).ToJson());
            return true;
        }
        catch (Exception ex)
        {
            _log.LogWarning("Could not mark an interrupted run: {Message}", LogText.Sanitize(ex.Message));
            return false;
        }
    }

    public RunHeader? LoadHeader(Guid runId) => Store.LoadHeader(runId);

    public ReviewState? LoadState(Guid runId)
    {
        string path = GetStateFilePath(runId);
        if (!File.Exists(path)) return null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return JsonSerializer.Deserialize<ReviewState>(stream);
        }
        catch
        {
            return null;
        }
    }

    private async Task SaveStateAsync(Guid sessionId, ReviewState state)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        await SafeFile.WriteAllTextAsync(GetStateFilePath(sessionId), JsonSerializer.Serialize(state, options));
    }

    public bool DeleteRun(Guid runId, string? editKey = null) => Store.DeleteRun(runId, editKey);

    public string? ReadProtocol(Guid runId) => Store.ReadProtocol(runId);

    private async Task WriteProtocolAsync(RunContext ctx)
    {
        string text = ProtocolFor(ctx.RunId, ctx.Request, ctx.State.SelectedSources.Except(ctx.State.UnavailableSources).ToList(), DateTime.UtcNow, ctx.State.InputFlags)
            + LivingModeText.Update(ctx.State.LivingUpdate);
        string path = Path.Join(ctx.Workspace, "protocol.md");
        await File.WriteAllTextAsync(path, text, new UTF8Encoding(false));
        ctx.State.ProtocolSha256 = RunManifest.Sha256(File.ReadAllBytes(path));
    }
}
